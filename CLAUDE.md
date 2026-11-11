# Bethesda Multitool - AI Assistant Instructions

## Project Overview

.NET 10.0 application for analyzing and converting Bethesda game data across The Elder Scrolls and Fallout titles (Morrowind through Starfield), on PC and console. Covers Xbox 360 memory dump analysis, file carving, and format conversion. Features WinUI 3 GUI (Windows), cross-platform CLI, and companion apps (BethesdaAudioTranscriber). Includes 8+ standalone tool projects (EsmAnalyzer, NifAnalyzer, PdbAnalyzer, RttiScanner, etc.).

## Critical Rules

### Tool Usage - NEVER use PowerShell for binary operations

- **NIF files**: Use `dotnet run --project tools/NifAnalyzer -f net10.0 -- <command> <file>`
- **ESM files**: Use main app CLI or EsmAnalyzer (see command reference below)
- **Never use** `2>&1` in PowerShell - breaks Spectre.Console ANSI output

## DO NOT RE-INVESTIGATE

These have been thoroughly investigated. Do not spend time re-researching them:

- **Split INFO records**: Xbox has MORE INFO records than PC (37,525 vs 23,247). Expected — the converter merges them.
- **Use MemDebug XEX, not ReleaseBeta PE.** The ReleaseBeta PE (`PowerPC:BE:32:default`, 85K functions) produces `halt_baddata()` stubs due to VMX instructions lacking pcode semantics, overlapping functions, wrong SLEIGH spec.
- **The MemDebug project has NO PDB symbols loaded** (all functions are `Function_XXXXXXXX`). Name-based lookup won't work. Use address-based lookup with cvdump-extracted addresses.
- **PPC thunk detection**: `mfspr r12, LR` = bytes `7D 80 42 A6` (NOT `7C 6C 02 A6`). Use Ghidra instruction API (`mfspr` + `bl` mnemonic check).
- **globals.txt module offsets** (`S_PROCREF: module, offset`) do NOT linearly map to VAs. Use `cvdump -s` output (`S_GPROC32: [section:offset]`) instead.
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
- **Child-worldspace terrain, Fallout 3 / New Vegas / Skyrim** (2026-10-22, TestOutput/pnam-parent-terrain-20261022):
  WRLD PNAM bit 0 (PU_LAND) makes EVERY exterior cell of the child LOAD its SOURCE worldspace's same-grid LAND
  (heights, normals, colors, layers), own LAND included: the parent, or further up while each world has bit 0 and a
  parent (no gap skipping); no LAND there = CreateLandscape's flat grid at the default land height (Skyrim: the
  source's). TESObjectLAND::Attach3D then CULLS quad q (0 SW, 1 SE, 2 NW, 3 NE) when (remapped AND the cell's
  reference list is empty: own children + world persistent refs keyed (int)x >> 12) OR XCLC byte 8 bit q, and in
  Skyrim all four when WRLD DATA 0x10. Collision is built first, so the heights stay. Fallout 3: 166 of 205 cells
  culled, Skyrim 191 of 350 + 5 partly. CellRecord.HiddenLandQuadrants is that mask (the 3D view, picking and the 2D
  map honor it; the planner writes XCLC byte 8 from LandHideFlags, never the mask). Read in the FNV X360 2010-8-22
  MemDebug (PDB), Skyrim LE TESV.exe (.map) and the 2021 Fallout 3 PC exe (names by shape); the cull emulated in all
  three, 0 disagreements. Own values sit in OwnLandHeightmap/OwnLandVisualData. A per-plugin parse applies the rule
  to that plugin ALONE: a DLC without the source LAND holds the flat default. So every load order must apply it again
  over the merged records: LoadOrderSelectionView does, and after RecordCollection.MergeWith call
  CellLinkageHandler.ApplyParentLandRulesToMergedRecords (the World Map and both profilers do; without it Skyrim's
  official DLCs put 20 child cells at z -27,000). XCLC byte 8 merges as the WINNING record's only: TESObjectCELL::Load
  re-creates the exterior data with its hide bits 0 before each XCLC (CreateCellData; Read in New Vegas, Fallout 3 and
  Skyrim, though retail Skyrim cannot tell: every official XCLC there is 12 bytes), so an 8-byte override hides
  nothing; only a dump cell (BMT reads no runtime ext+8) takes the Load Order's byte. A dump
  preview keeps the terrain its capture already selected (captured LAND, optional master hole-fill) and recomputes
  only the hide flags and the cull (ApplyParentLandRulesToMergedRecords preserveEffectiveTerrain, the World Map and
  the renderer profiler for a dump). No New Vegas child sets bit 0 (all
  0x0004); TES4 keeps its WNAM rule for the terrain; Oblivion's own cull: next bullet.
- **Oblivion remap cull** (2026-10-27, `4a1bfc90e`;
  docs/formats/oblivion-remap-cull-20261027.md): in Oblivion 1.2.0416 (read and emulated, binding verifier) every LAND
  of a world whose WNAM resolves carries 0x400 from SetCell (no PNAM in TES4), reads none of its own geometry and loads
  the ROOT ancestor's same-grid LAND, and TESObjectLAND::Attach3D culls the Land node of ALL FOUR quads when the cell's
  object list is empty or its CELL DATA has 0x08 (read for an exterior only there; XCLC is 8 bytes, no hide bits). The
  list: own REFR/ACHR/ACRE (an ESM's type 9 group, type 10 only before type 9 or alone, never type 8; an ESP's every
  group, the ESP listing path Inferred; no fresh deleted or non-bound NAME; disabled ones count) plus the world's
  persistent refs keyed by fistp (round half to even; the x87 mode in play Inferred) >> 12, Fallout 3's key, not New
  Vegas's truncation. Collision is built first and stays; the Water node is a sibling and stays; whether the culled
  Land node carries the grass is Open (no QuadNodeChild caller attaches under it). BMT: HiddenLandQuadrants All or 0,
  set in the parse's TES4 branch and recomputed by the Oblivion branch of ApplyParentLandRulesToMergedRecords (each
  changed cell copied; a dump preview culls too). Oblivion.esm: 1,668 of the 2,001 gridded cells of its 30 WNAM
  children hidden whole (1,654 empty, 14 DATA 0x08; the 12 XCLC-less CELLs at (0,0) included), 333 drawn, none
  elsewhere; the ten official plugins change none. Stated: BMT maps groups 8/9/10 in any order and keeps deleted and
  non-bound references (0 retail cells); its terrain is still the TES4 rule (own LAND in 212 drawn cells, 175 unlike
  the root's). Water: see Exterior cell water.
- **Flat default plane, Fallout 3 / New Vegas / Skyrim / Oblivion** (2026-10-26, TestOutput/flat-default-land-20261026;
  docs/formats/landscape-default-plane-20261026.md): in a world that does not remap its LAND (FO3/NV/Skyrim: no PNAM
  bit 0 parent; Oblivion: no WNAM that resolves) a gridded CELL with no LAND (GetLand makes one) or whose LAND has no
  VHGT draws TESObjectLAND::CreateLandscape's grid: 4 x 17 x 17 at 128, normals (0,0,1), colors (1,1,1,0), z = the
  world's OWN DNAM land height, else -2048.0 (Oblivion: always -2048, it has no DNAM). A VHGT-less LAND keeps its own
  VCLR/BTXT/ATXT over it (Read in Skyrim and Oblivion, Inferred in FO3/NV). Texture = a default built in code, no
  form: FO3/NV Landscape\DirtWasteland01(_N), Skyrim Landscape\Dirt02(_N) (BMT had Dirt01), Oblivion
  Textures\Landscape\Default.DDS (BMT had TerrainHDDirt01); it is also the base of every BTXT-less quadrant and
  FormID-0 ATXT, and a plane's quads take no neighbor layer. Hidden only by XCLC byte 8 bits and Skyrim WRLD DATA 0x10
  (the empty-list cull needs the remap bit); Oblivion never culls it. Water stays iff the plane lies below it (Exterior
  cell water: the stored has-water bit decides nothing). Read and emulated in NV 1.4, FO3 2021, X360 2010-8-22, the TESV.map exe (2013-07-17; the shipped 1.9.32 dump holds the same Dirt02 defaults) and Oblivion 1.2.0416; 80 of
  86 claims verified, none refuted. BMT: LandHeightmap.Origin EngineDefaultNoLand/NoHeights (EngineDefaultRemapped for
  the PNAM case) and CellRecord.HasLandRecord from every LAND header (DATA-only LANDs in, Oblivion relics out);
  EngineDefaultLandScope: a dump None, a lone plugin only under its own CELLs and in no world a missing parent may
  remap, the Load Order view (FO3/NV/Skyrim plugins) wherever it knows the LAND (not under a missing master's CELLs,
  not in a world whose parent a missing master may hold). The merged helper re-derives the plane over a MergeWith
  fold, Oblivion included, and takes the fold as a complete order (it has no master list, so an absent master's CELLs
  and worlds may get planes); MergeCellPair lets the base LAND through a NoLand plane. Owner bound
  (CellLinkageHandler.LandlessCellPlaneRadius = 2): a LAND-less CELL with no reference gets a plane only within 2
  cells of authored content; CELL-less grids get none. Views draw it (the 2D textured layer, in every game and in
  dumps, tiles only cells with terrain); framing, capture subjects, record reports, exports and the dmp-to-esm planner
  ignore it. Stated gaps: tiling (BMT 8 a cell, engine UV 16/24), LOD,
  Skyrim's stale LoadedLandData base (a recycled object shifts any LAND drawn without VHGT, the remapped default
  included; frequency Open), islands and CELL-less grids a player would load.
- **Land triangulation, Fallout 3 / New Vegas / Skyrim / Oblivion** (2026-10-27,
  83f5ef45f; docs/formats/landscape-triangulation-20261027.md): quadrant square (c, r),
  counted from the quadrant's SW vertex, is DRAWN with the SW-NE diagonal (v00-v11) when c + r is even and SE-NW when
  odd. Skyrim builds one 512-triangle list (InitSDM, TESV.map image 0x0050F1A6; the shipped 1.9.32 the same bytes) that
  every quadrant's NiTriShape copies; Oblivion stores one 1,021-index strip (0x00B08BA8, MakeLandTriStrips 0x004BFF00)
  that FO3 and NV copy byte for byte (NV X360 big-endian). 16 and 32 are even, so quadrant, cell and world parity agree:
  it IS BMT's AlternatingCheckerboard, TerrainSurfaceTopology.ForGame for all four. ForRenderCache hands it to
  TerrainRenderer12 (drawing, shadows, mirror, the 2D overlay's depth pre-pass) and TerrainRaycaster (picking); `render
  world-terrain` and `render world` pass ForGame(game), so they draw every game as the live view (before 2026-10-27 the
  fixed diagonal in every game). The height query (GetCoordData + plane) takes the same triangle in every build read
  (ev-6); in Skyrim (ev-7, the TESV.map image) grass, COC placement and footsteps use it. Skyrim grass
  (GrassScatterProfile = the checkerboard; CreateGrass read in the TESV.map image, the shipped build's grass path
  Inferred): the slope gate and fit to slope take that triangle's unit face normal; ON the 128-unit lattice (truncated X
  and Y both multiples of 128) a compare against stale stack bytes may hand them the stored vertex normal instead (Read
  and Emulated; in play Open; BMT takes the face normal). Oblivion's CreateGrass is read too (`8415f3437`; the Oblivion
  grass bullet below). Since `d9be3b412` the World view's walk and ortho focus stand on the drawn triangle too
  (TerrainHeightSampler over the render cache's ForRenderCache topology; the walk's placed-mesh candidates unchanged); a
  caller without a render cache and every other game keep the bilinear sample. Still bilinear in every game, each an
  owner-approved follow-up: the 2D textured layer and the shoreline mask; and GetCoordData gives an interior grid line
  and the 1-unit band after it to the PREVIOUS square where BMT's floor gives them to the next (heights agree on the
  line and can differ in the band, which the walk now reads; the face normal, read by Skyrim grass's slope gate and fit
  to slope, can differ, and about a third of the modeled placements in SkyrimGrassCheckerboardRetailTests' cells sit on
  such a line: SA-3). Retail: 54.1% (Skyrim.esm) and 41.9% (Oblivion.esm) of squares are not planar; the even half
  moved, by |twist| / 2 at the center (Skyrim.esm p99 88, max 1,016 units). Open, not settled here: COLLISION, a Havok
  sampled heightfield (17 x 17 a quadrant) emulated SW-NE in EVERY square in all four games with the rays not re-run, so
  equal to the drawn surface on even squares only; Skyrim SE's drawing use of its identical list; the 0xC00 checkerboard
  list's one other reader, a save-path normal rebuild (Oblivion Read; the NV name by analogy Inferred).
- **Oblivion grass (CreateGrass)** (2026-10-28, `8415f3437`; docs/formats/oblivion-grass-creategrass-20261028.md;
  Oblivion.exe 1.2.0416, Read and Emulated, checked by an independent verifier whose unicorn rig ran the game's own
  grass code over Oblivion.esm: on three Tamriel cells the investigator's model matched the binary's lists on all 10,592
  positions and on 10,591 W values and dimmers; the committed C# reproduces all 10,592 rows,
  Tes4GrassPlacementRetailTests pinning the SHA-256 of the binary's lists). 0x004C0640 builds a LAND's params once at
  attach: eval cells at quadrant columns and rows 2, 6, 10 and 14; the base texture (1 - the layer opacities), then the
  layers with an opacity above (double)0.1f; three resolved GNAM GRAS a texture (iMaxGrassTypesPerTexure 2, `jg`); 16 a
  cell; grid density/100 where the weight exceeds fTexturePctThreshold 0x3E99999A (0.3), cleared when its float-summed
  mean is below it, so a GRAS of density 30 or less NEVER grows (39 of 108; a cleared parameter still counts).
  CreateGrass 0x004EA8A0: count = trunc(512/posRange) & 0xFFFF, above 6 set to 6 with the densities DIVIDED IN PLACE by
  6/count (they rise, and creep on every rebuild); index = round to nearest even (Inferred) of c x 3/count, the fraction
  possibly negative, a neighbor blended in only where its fraction exceeds 0.01; chance = trunc(d x 32768); MSVC rand
  (per thread, time-seeded at first use), reseeded by AddGrass with floor(x) << 16 | floor(y) & 0xFFFF for every
  instance; x = u x posRange + origin + c x 512/count, u from ONE draw doubled, origin = the center vertex - 256; X and
  Y floored; height = the checkerboard plane (0x004C3030 sends a LATTICE LINE to the PREVIOUS square and quadrant: local
  768 is square 5 with fx 128), floored after the water gate; normal = the key vertex's stored VNML ALWAYS (the
  interpolating branch is dead), normalize3(2n) with fit to slope and no vertex lighting; the slope gate on it; each
  component's min(n/2 + 0.5, 0.97) packed into the position fractions; a candidate the jitter moves off the cell stands
  on the LAND of the cell under (int)x >> 12, (int)y >> 12 (the west or south neighbor, through TES), colored at the
  packed position. AddGrass 0x007C4F50: W = floor(hr x u x 100) + v, v = (cr/2 x t + 1 - cr) x dimmer, 0.99 when at
  least 1 and 0 below 0. GRASS2020 decodes the normal from frac(position) and multiplies frac(W) into the vertex color;
  yaw c = 2(frac((x + y) x f32(1/17)) - 0.5) (bits 0x3D70F0F1; the listing prints 0.0588235, whose own float is a near
  miss), s = +sqrt(1 - c^2); scale 1 + 0.01 W ScaleMask; c5 = (0, 0, 2000, 1000) from the CPU, d = the 4-component clip
  length (about sqrt(2) x depth). BMT: Tes4GrassPlacementRules / Tes4GrassLand / Tes4GrassRandom /
  Tes4GrassPlacementBuilder (GrassPlacementBuilder dispatches Oblivion there), the record in the matrix w-lanes (decoded
  normal, frac(W)), which GrassInstancePayload.CarryFrom keeps through the renderer's billboard and animated matrices
  (FO3/FNV's too), and WorldRenderCache.ExteriorCellsByGrid for the neighbor LAND. Stated: one fixed seed (0x12345678)
  per cell, the first build, every eval cell built, 53-bit x87, the fit-to-slope frame's in-plane axes and its
  unnormalized up (89 of 108 GRAS set bit 2), ScaleMask from the uniform-scale flag, d without the near term, BMT's
  water route (SA-7), a candidate dropped where BMT holds no neighbor terrain, the LAND loader rules (z = round(VHGT
  sum) x 8), the yaw from the record's absolute x and y (c20 holding the record unchanged is Inferred). Open: the thread
  and the other rand callers, the record's upload to c20, the nrm-permutation flag, the D3D9 FPU precision, 0x004CACE0,
  grass on culled quadrants, the threshold-0 near miss's gap to the rig. Bucket B: Tes4GrassPlacementRetailTests
  (SHA-256 of the binary's lists). The drawn grass and its distance fade are not yet checked in the GUI.
- **Exterior cell water, Fallout 3 / New Vegas / Skyrim / Oblivion** (2026-10-27, `4a1bfc90e`;
  docs/formats/exterior-cell-water-20261027.md): CELL Load forces has-water ON for every exterior (a created cell too;
  Read in NV X360, Skyrim and Oblivion, Inferred for the FO3 and NV PC), so the stored DATA bit decides nothing; after
  LoadVertices the loader KEEPS it iff the minimum of the WHOLE LAND the cell loaded (culled quadrants included; the
  source's for a PNAM child, the root's for a WNAM child, the flat default without LAND/VHGT) is STRICTLY below
  GetWaterHeight() (equality and NaN dry; then GetWaterHeight is -FLT_MAX). The cull never touches water: one bit a
  cell, and in Skyrim (DefaultProceduralWater.NIF, 1,089 vertices, -2048..2048, at the cell CENTER) and Oblivion (a
  grid-slot object at the center, extent Inferred) one surface covers it, so a kept cell's hidden quadrants show water
  (FO3/NV: BGSAutoWater polygons from the LAND triangles crossing the plane, side Inferred). GetWaterHeight: FO3/NV
  XCLW unless exactly FLT_MAX, else the cell's OWN world's DNAM water, else 0.0 (PNAM bit 3 = water TYPE only); Skyrim
  XCLW rounded at load below 2^31 (-FLT_MAX, -2^31 -> -2147483648.0: dry), else the PNAM bit 0 chain's DNAM water
  (none: 0.0); Oblivion XCLW else 0.0, every world. Read in FO3 2021, NV 1.4 and X360, TESV.map and 1.9.32, Oblivion
  1.2.0416; emulated, binding verifier. Hidden cells: Oblivion keeps 542 of 1,668, Skyrim 51 of 220 (47 at Tamriel's
  -14,000), FO3 0 of 166, NV 0 of 1. BMT: WorldWaterCatalog + EngineCellWater over EVERY exterior cell of the four
  games on the heights BMT holds (none: the world's default land height), CellRecord.StoredWaterHeight the raw XCLW;
  3D one quad per kept cell (37,580 / 27,560 / 9,588 / 16,917 under-land quads gone, and the floating sheets over cells
  BMT holds no terrain in: Skyrim Blackreach, the New Vegas Freeside worlds, Fallout 3 DCStreet02); 2D masks fill a
  kept cell's hidden quadrants, HeightmapRenderer.GetHiddenLandWaterCells admits one hidden whole (2D, exports, `world
  preview` with the water on). Grass gates against the value AFTER the recompute (a dropped cell at -FLT_MAX, passed
  as float.MinValue; the binding verifier's lean, timing Open); Oblivion's grass keeps BMT's route (its CreateGrass
  gates on 0x004CACE0, read by the investigator alone as XCLW under CELL DATA bit 1, else -FLT_MAX: the Oblivion grass
  bullet's SA-7). Stated: the FO3/NV decision takes the engine's height, the drawn height BMT's PNAM bit 3 route (0
  retail cells differ; official DLC orders not censused); Skyrim's 48 kept cells hidden only by the empty list draw the
  first attach (a loading screen's AttachAllLand3D would draw their land: the auto-water REFR joins the list);
  Oblivion's 3 drawn cells decide on BMT's own LAND; MossMotherCavernWorld's 9,999,999 is none. The windowless `render
  world-terrain` and `render world` draw that water only with --water (`91d5763e5`; the 3D view's admission over the
  selected cells, so a hidden cell's kept water frames the capture).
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
  20.2.0.7/12/83 little-endian: Special Edition (BS 100) actors are REFUSED (NpcCompositionExportAdapter,
  NpcExportSceneBuilder.ValidateOriginalSkyrimSource). READ: the head IS the baked FaceGen NIF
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
  (ActorThumbnailRecipe revision 15, `4a3a14b99`; 16 since `c5c423b5b`, 17 since `b8f8ecebf`). Hair, brows and hairlines
  that BLEND with no alpha test draw ordinary blending, not alpha-to-coverage, and keep BLEND in a GLB (BSBatchRenderer
  turns coverage off for untested batches; NifAlphaClassifier, `19fbf2cba`). BMT limits, reported as issues: leveled
  outfits and templates, overlapping outfit slots, other template flags (generated equipment withheld), LVLN templates;
  WEAP MODS swaps are not read.
- **Original Skyrim actor pose** (2026-10-25/27; the same TESV.exe; docs/formats/nif-animation-engine-behavior-20260925.md
  "Explicit original-Skyrim HKX clip binding"). Havok2010PackfileReader reads ONLY packfile v8 "hk_2010.2.0-r1", 32-bit
  LE layout 04 01 00 01 (the original release's; any other version or layout, external imports or exports, or a known
  class with another signature is REFUSED; layouts checked against serde-hkx, MIT); its spline sampler reproduces the
  retained raw runtime samples of mt_idle.hkx (275 times: TRS within 4 ULP, scale and float tracks bit-exact). Binding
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
- **Oblivion fire cards: lighting mode 0, legacy stencils, billboard frames** (2026-10-27,
  FIRE-1, 03786afa3; docs/formats/oblivion-fire-cards-20261027.md): Oblivion.exe's
  NiVertexColorProperty::LoadBinary (0x00706690) ORs a pre-20.1.0.2 stream's u32 Vertex Mode and Lighting Mode,
  unmasked, into flags bits 4-5 and 3 (a Flags-only read marks 19,643 visible TES4 shapes lighting mode 0, the u32
  fields 191). The fixed-function apply 0x00776880 (Read, emulated) turns D3D lighting off for lighting mode 0 with
  source 1 or 3 (the vertex color shows) and keeps it on with no lights and zero ambient for source 0 or 2 (the
  material emissive shows); that a shader-property-less TES4 shape reaches that apply is Inferred (O-9: the
  NiD3DDefaultShader and NiD3DShader paths reach it; which shader the engine binds to these shapes was not traced).
  BMT: NifLegacyEmissiveLightingPolicy (TES4-era, no shader property; the material alpha still multiplies on the
  vertex-color route, A-3). A NiStencilProperty below 20.1.0.3 stores Draw Mode as its LAST u32 (Flags u16 only through
  10.0.1.2; body 31 / 29 B); all 1,459 TES4 stencils are DRAW_BOTH (D3DCULL_NONE, apply 0x0077FC50), which the old u16
  read saw as 1 or 0; the shared reader makes them double-sided in every path (world view, Model Tools, NPC sprites and
  exports, body meshes included). NiBillboardNode::RotateToCamera (0x00721B70) faces by the mode & 7 (LoadBinary ORs
  bit 3 into every loaded mode): mode 1 turns the node about its OWN local Y (W = W0 Ry), mode 5 replaces its rotation
  with [[-b,0,a],[a,0,b],[0,1,0]] (W0 discarded, det +1); translation and scale untouched; 2,000 emulated trials agree
  within 1.22e-5. BMT faces TES4 modes 1 and 5 in the recorded BillboardNodeFrame (decoded mesh cache v101); TES4 stored
  12 and 10 now take the minimum-arc route of modes 4 and 2 (A-11); Fallout 3, New Vegas and Skyrim keep
  NifBillboardFacing.ResolveRotation. Not done: NiParticleSystem (543 of 543 rejected, FIRE-3), the cut-2 mode 5
  mapping, the GLB export's lighting mode 0; FlameNode attachment (FIRE-2) and the NiFlipController flipbook (FIRE-4)
  landed in `a8bccee1e`: the next bullet.
- **Oblivion flames: FlameNode attachment and the flipbook** (2026-10-28, `a8bccee1e`;
  docs/formats/oblivion-flame-attachment-20261028.md; Oblivion.exe 1.2.0416 read by an investigator and an independent
  verifier, the flip clock and index emulated): TESObjectREFR::Load3D (0x004E4080) attaches flames when the 3D root's
  extra data named "BSX" has bit 4 and the REFR header bit 7 (Turn Off Fire) is clear (set: detach, the FlameCap hidden,
  a matched FlameNode's children dropped). The walk examines the root and recurses only into exact-NiNode children (the
  verifier's read alone, A-1; retail cannot tell it from IsKindOf); a node passing _strnicmp(name, "FlameNode", 9) takes
  the 3D of the winning STAT at FormID char[9] - 0x12 (digits: 0x1E..0x27, the ten Fire\ models) or tolower(char[9]) -
  0x39 (letters: 'a' 0x28, 'l' 0x33, 'm' 0x34 XMarkerHeading, 't' 0x3B XMarker; none in retail), its root reset to the
  identity, so the flame takes the FlameNode's world, scale included (TorchTall01: T 23.6874 up, S 1.0392303); BASE*
  children (case-sensitive) are detached first; each attachment gives every controller one random phase (rand() % 1000)
  / 100. 201 FlameNodes in 108 models (72 need the prefix: FlameNode0@#k, and forgeopen01's FlameNode07 is 0x1E, not
  0x25; none has authored children), placed by 8,841 references, 17 of them Turn Off Fire. ⛔ Not 202: the verifier's
  string scan took a NiDefaultAVObjectPalette entry of candleskinny01 for a second FlameNode0 with children (block
  ownership settles it, OblivionFlameAttachmentRetailTests). BMT (OblivionFlameAttachment, OblivionFlameForms; the world
  view and `render world` only, no load order elsewhere): vertices carried by S(R0)^-1 x F, node frames by R0^-1 x F, a
  billboard flame root turned off the identity refused; the flame's cards kept out of the host loop with no source block
  (no host skin, sway, rigid track or MODS override, no Havok, no visual-soup collision); the phase a SplitMix64 of
  (REFR FormID, ordinal); a Turn Off Fire reference is its own variant (MeshId and cache key "#flames-off"); the
  decoded-mesh disk key folds the flame table's identity (decoded mesh cache v103). NiFlipController::Update
  (0x006D1960): scaled = f32(freq t) + phase, LOOP fmod over [start, stop], REVERSE folding the scaled time without
  subtracting start (C1); STEP takes the next key when p >= 1 (C2), and at or before the first key the first key's
  value; index TRUNC(value + 0.01) with its low 32 bits clamped unsigned to n - 1 (verifier, unicorn; Ghidra prints
  ROUND); slot 0 only. The ten flame NIFs' 20 flips drive 22 cards (fireopenmedium and fireopenmediumsmoke each give a
  second card the same texturing property). BMT (NifFlipbookReader, NifFlipControllerPlayback; TES4-era streams only,
  480 of 480 game samples; at 10.1.0.104 through 10.1.0.108 the view reads past NiInterpController's Manager Controlled
  bool, and a set bool refuses as manager-controlled, Inferred: the three retail 10.1.0.106 flips, menu meshes, set it
  and flags bit 0x20): in the world view every frame is acquired with the mesh, the per-draw route (every retail flame
  card is a billboard) on the reference's phase, the instanced route on the stored phase, a capture waiting for every
  frame. Model Tools > Viewer and the Assets preview cycle the flips the selected NIF itself carries, on the viewer
  clock at the stored phase (NifBrowserService.PreparePreviewFlipbooks; Play, Pause and Seek do not drive them), and a
  TES4-era native preview keeps each billboard's mode and node frame with the authored rotation left out of its
  geometry, so the card faces the camera once (NifExportExtractor collectBillboards; GLB builds keep the authored
  transforms); at time zero, as in the tiles, the stored base map. ⚠ The point light still sits at the REFR origin (the
  engine hangs it from AttachLight, 39 of 57 LIGH models); actor-held torches and AddFlames / RemoveFlames are not
  modeled. O-9 stays Inferred: NiDX9Renderer falls back to the NiD3DDefaultShader (renderer+0xA94) when geometry+0xBC is
  not a NiD3DShaderInterface; the +0xBC writers are unread. Qualified by the foundation (2026-10-29): two world-view
  frames of Sage Glen Hollow from one camera (the renderer profiler) in which both attached torch flames change, and the
  original fire\firetorchsmall.nif in Model Tools, upright, camera-facing through a horizontal orbit and visibly
  animated (a candle opened after it shows no stale flame); the Assets preview, frame parity with the game, particles
  and animated export are open, and the owner's review is pending.
- **Oblivion shields hang from their Prn parent** (2026-10-27, `80ec4f228`; Oblivion.exe, the addresses in
  NpcWeaponAttachmentResolver): an item with BMDT bit 13 (the shield slot) is a rigid model attached to the node its
  ONE model root's `Prn` NiStringExtraData names (inline SizedString names; the extra data is found by exact name
  before its type is checked, 006FF9C0/00479176), the node name compared CASE-SENSITIVELY (NiNode lookup 0070AC00 ->
  007073F0). 00479288 calls NiNode slot +84 (0070AF00), whose setter 007074B0 changes only the parent pointer, so
  the model keeps its own local transform (no root rotation cancelled or applied twice). A missing, duplicated or
  non-string Prn, more than one root or a parent absent from the actor's pose OMITS the shield with a warning:
  ⛔ never the left-wrist rule BMT used before (Fallout 3's). Actor tiles redraw (ActorThumbnailRecipe revision 13).
- **Oblivion sky: cloud layers, color windows, stars, moons and HDR eye adaptation** (2026-10-28, `7cb7139cc`;
  docs/formats/oblivion-sky-hdr-20261028.md; Oblivion.exe 1.2.0416 read and emulated, independent verifier;
  shaderpackage013 disassembled): Clouds.nif root child 0 (CloudDome:0, 289 vertices) is DNAM + NAM0 type 9 + DATA byte
  2, child 1 (CloudDome:1, 145) CNAM + type 2 + byte 1 (WTHR load 0x4EDF20, Clouds::Initialize 0x53BDB0, Clouds::Update
  0x53B730). ⛔ Not CNAM first (BMT's mapping until `7cb7139cc`). At load every cloud vertex's RGB becomes (1,0,0) with
  its alpha kept (0x541790), so the tint is BlendColor0, the hour's NAM0 color; alpha = texture alpha x vertex alpha
  (Tes4SkyCloudRules). The scroll is V ONLY: wind/255 x byte/255 x 0.1 (fWeatherCloudSpeedMax) per real second, the
  frame time capped at 0.166 s (timer 0x47D170); Clear after 60 s V 0.0438293 / 0.0968858. Every NAM0 window widens by
  fDaytimeColorExtension (Oblivion.esm 1.0, exe 0.5; 0x53FC10/0x53FC90;
  AtmosphereState.ClimateTiming.DaytimeColorExtensionHours from the GMST, which the schema bridge keeps for Oblivion
  since `7cb7139cc`: RecordParser, MoonGmstRegistryTests), the cloud rows included, and the stars fade on those windows
  (the CreationColorWindows curve; 0 from 08:00 to 18:00 on DefaultClimate). The moons draw ADDITIVELY (NiAlphaProperty
  0x200D), so the all-zero *_new stubs add nothing (no hidden phase); a normal-blend MoonShadow.dds disc (white DXT3:
  4-bit alpha 15 on 198,379 texels, 1 to 14 on 4,100, 0 on 59,665; OblivionSkyRetailTests keeps every bin) in the NAM0
  type 0 color at min(moon fade, stars alpha) sits behind each moon (shadow geometry Assumed). BMT draws Oblivion's sky
  as Sky Root's attach order suggests (Sky ctor 0x5411D0: atmosphere, stars, sun, Moons Root, clouds; the draw order
  itself Inferred): atmosphere and stars, then sun and moons, then clouds. ⚠ HDR006 weights the HISTORY: A = k x history
  plus (1 - k) x average, k = speed^clamp(15 dt, 0, 1), then the length clamp from above (the 0.01 is a divide guard,
  never a floor); this is the REVERSE of FO3/FNV's ISHDRADAPT, so the rule is TES4-only (ClassicAdaptWeighting.History;
  AdaptFactor = 1 - k, the speed unclamped; dt = 0 holds). Nothing but an explicit clear, the 0x405440 reset callback
  (Inferred: device reset), the multi-GPU per-frame path, construction and destruction resets the history (no
  cell-change reset). A constant view mean never changes the exposure under yaw: the owner's brightness swing was BMT's
  reversed weight (90% after one frame where the engine takes about 0.43 s). Interiors take [BlurShaderHDRInterior] (0.5
  / 1 / 1 / 2.25, radius 7, passes 1, bright clamp 0.225, emissive 1: the last four Read by the design review only),
  never a weather's HNAM; exterior HNAM fields (> 0 else the INI value) lerp through a transition
  (GpuTonemapSettings.ForOblivion). Under HDR cloud RGB also takes HNAM+0x20, LUM ramp no tex (SKYTEX.pso Params.y,
  gated on the HDR flag alone; stated, the 0x540850 mapping single-source: SceneSkyColorTransform.CloudScale). Open: the
  owner's black fast layer (the authored type 2 night band (4, 12, 23) is the lead), lightning on the lower layer,
  HDR-off clouds, the 0x53C100 angle fade, the pass-3 mean, 0xB2C7A4's writer order. Bucket B: OblivionSkyRetailTests.
  Qualified by the foundation (2026-10-29): one world-view capture of Tamriel in Clear at noon (the renderer profiler)
  shows resolved clouds over the landscape (34 scene meshes missing in it); the day cycle, exposure over time, cloud
  motion and the moons are not yet checked, nor anything in the GUI, and the owner's review is pending.
- **Morrowind fixed-function rules** (2026-10-28, `96a527a4e`; docs/formats/morrowind-fixed-function-20261028.md;
  Morrowind.exe Steam 2026-6-15, plain x86 PE, base 0x400000, read by an investigator and an independent verifier):
  SPECULAR is never on for a NIF (SetState 0x6b82a0 reads only the static default NiSpecularProperty [0x7de3d8], Flags
  0). NiZBufferProperty: ZWRITEENABLE = Flags bit 1, ZFUNC = bit 0 ? the function : ALWAYS, ZENABLE never from a
  property; 4.0.0.2 stores no function, the creator 0x6e76c0 sets TestFunc 3 = LESSEQUAL (map 0x6b7d70); retail Flags 1
  on 1,069 blocks and 3 on 307 (⛔ not 1,070: a raw scan read particle payload in bloodsplat3.nif as a property).
  NiVertexColorProperty (Vertex Mode, Lighting Mode) through the apply 0x6bb200: (0, 1) ignores vertex colors, (1, 0)
  draws them unlit, (2, 1) ambient + diffuse lit; retail (0, 1) x 553, (1, 0) x 1. ⚠ A shape without its own property
  keeps BMT's draw: 0x417880 attaches 'worldRoot vertexColorProperty' (2, 1) and 'worldObjectRoot zBufferProperty'
  (Flags 3) above placed references (the designer's read, not verified: Inferred). Textures: ResolveFile 0x47a960 swaps
  ONLY .tga/.bmp to .dds, tried first, then as stored (ModelDocument; the legacy resolvers keep their any-extension
  rule, owner call 7.4): 4,367 of 4,420 retail names resolve; archives Morrowind.bsa then [Archives] 0, 1 ... searched
  from the LAST HIT (0x4936a0), so 53 byte-different duplicate names depend on lookup history (BMT keeps its file-name
  order, owner call 7.3). Every collision root is SetAppCulled at attach (0x4f16cc) and no code culls an AvoidNode
  (K8-5c): NifSceneGraphWalker walks an AvoidNode as a node, but every shape beneath a RootCollisionNode stays out, so
  in_lava_1024's AvoidNode26 (under RootCollisionNode25) draws nothing. Text keys: 150 groups (0x78a970), kinds
  (0x78b0a8), names table[kind + 8 key] (0x78abc8) and each group's OWN key list (0x78b300; the design review's and the
  stager's read, not in the verifier's verdict); frames ROUND(float32(time x 15)) (the product stored to a float before
  its fistp, 0x4c34a6), half to even (x87 control word Assumed); typed as bmt.nif.tes3-text-keys rows with every note
  (parts past 1,024 notes or the row budget; a model whose notes pass ModelDocument.MaximumNativeStates or one payload's
  characters is refused; a bad-note quotation stops at 256 characters), no playback (.kf not read; the 668 retail bad
  notes are head models' Talk/Blink). The vertex-color rows, the specular rule and the .dds-first order rest on PARTIAL
  verdicts' confirmed parts. BMT: NifTes3FixedFunctionPolicy in the world extractor and the standalone
  NifExportExtractor scene (Model Tools > Viewer, the Assets preview, `render model`), NifModelMaterialReader and
  NifModelTextureSource (ModelDocument), Tes3AnimationGroups, NifModelTes3TextKeys; decoded mesh cache v104. The
  standalone scene now also keeps the world extractor's NiUVController scroll in every game (NifUvScrollResolver:
  endpoint slopes, not the stored tangent handles). Open: the passive-decor clip (K8-6b), 0x6bb6c0, the lookup history,
  the AvoidNode look (O-7). Qualified by the foundation (2026-10-29): 18 hierarchy and 4 original UV cases beside 343
  synthetic and 29 original ones retained, and the `render model --time` lava and oil captures; general curve and
  original-game parity and O-7's coplanarity are open; not yet checked in the GUI.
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
- **Localized strings in record views, Fallout 4 / Fallout 76 / Skyrim** (2026-10-29, `f85904c27`;
  docs/formats/localized-strings-record-views-20261029.md holds the loader classes, counts and open items; Read in the
  2019 Fallout4.exe 1.10.155 with its PDB and verified independently; the Fallout 76 and Skyrim kinds are Inferred from
  it and agree on every value). A localized field reads its table by LOADER CLASS, not by signature: INFO NAM1 reads
  .ILSTRINGS; TESDescription's DESC, BOOK CNAM and QUST CNAM read .DLSTRINGS; every other lstring reads .STRINGS (FULL,
  LSCR DESC, DOOR CNAM/ONAM, QUST NNAM/NAM1, INFO RNAM; TERM DESC too, Inferred). A plugin resolves against its OWN
  tables, never a master's; id 0 is "", an id no table holds shows "LOOKUP FAILED! (.<EXT> 0x<ID8>)". ⛔ Near misses: the
  kind by signature (Fallout 4 359 values move, Fallout 76 593) and a master's tables for an override. BMT:
  LStringFieldKinds and SchemaRecordDecoder (Value the text, RawValue the id, DecodedNode.StringTable the table). ⚠
  Still raw: lstrings in an unsigned array inside a group (quest log entries QUST CNAM, INNR WNAM, Fallout 76 QUST
  PEWR), GMST string settings, non-localized plugins. Bucket B: LocalizedNestedStringRetailTests. Qualified by the
  foundation (2026-11-11, `007a3f02c`, together with the profiles below): both builds, the focused tests and 20
  original-asset cases; not yet checked in the GUI.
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

## Main App CLI Commands (btool)

```bash
# Run main app
dotnet run --project src/BethesdaMultitool -f net10.0 -- <command> <args>

# Format-agnostic commands (auto-detect file type: ESM, DMP, ESP)
search text <file-or-dir> <pattern>    # Text search in any binary file
search hex <file-or-dir> <hex-pattern> # Hex byte search (e.g., "6B F8 11 00")
stats <file>                           # Record type statistics (categorized table)
list <file> [-t TYPE] [-f FILTER]      # Browse reconstructed records
show <file> <formid-or-editorid>       # Inspect record detail (NPC, quest, etc.)
diff <fileA> <fileB> [-t TYPE] [-f ID] # Compare records between any two files
analyze <file>                         # Analyze memory dump structure
world <markers|cell|persistent|heightmap|preview|lod> <file>  # World/terrain analysis (subcommands only)
world preview <plugin> -w <world> --x X --y Y -o <new.png>  # Windowless CPU 2D terrain PNG (`6389af243`):
                                       #   --size 1..32 cells a side (default 8) from cell (X, Y), 33 px a cell, north
                                       #   up, cropped to the visible terrain (with the water on, also to the hidden
                                       #   cells whose water the engine keeps); engine-default planes drawn and counted,
                                       #   absent cells transparent, hidden quadrants transparent but for the water the
                                       #   engine keeps over them, the world's water unless --no-water; --colorful,
                                       #   --load-order. -w is an EXACT EditorID or hex FormID
                                       #   (plugin:FormID with --load-order), never a substring or a default world; a
                                       #   new .png only, never overwritten. Exit 0, 1, 130 canceled.
world lod <data-folder-or-file> -w <world> [--x X --y Y] [--json] [-o <new.json>]  # Object LOD census (`88f7cefb9`)
                                       #   from mesh archives only, no plugin: .lod grid, blocks per archive and level,
                                       #   refused names, orphans, instanced blocks decoded; --x/--y: the selection at
                                       #   that cell's center (Fallout 4 float32 rule, m = 1). -w exact EditorID; -o new
                                       #   file only. Exit 0, 1 (bad argument, no .lod, a block not read), 130 canceled.

# ESM commands
esm <file>                      # Default ESM analysis
esm stats <file>                # Record type statistics
esm dump <file> <type>          # Dump records of type
esm trace <file> -o <offset>    # Trace structure at offset
esm convert <file>              # Convert Xbox 360 ESM to PC format
esm reports <input> -o <dir>    # Emit GECK-style CSV/TXT per record type
                                  #   (includes persistent_objects.csv, non_persistent_objects.csv
                                  #    with InstanceEditorID columns, plus per-type reports)
esm semdiff <f1> <f2>           # Semantic field-by-field diff
esm diff --xbox <f> --converted <f> --pc <f>  # Unified 2/3-way diff
esm cell objects <file> <cell>  # List placed objects in a cell
esm cell npc-trace <file> <id>  # Trace NPC from FormID to cell
esm actor-details <source> <form-id> [--level N [--seed S]] [--output <new.json>] [--load-order <plugins...>]
                                  #   The GUI's Actor details as JSON (statistics, template groups, inventory) from an
                                  #   ESM/ESP or DMP; --seed (needs --level) adds a seeded inventory preview; --output
                                  #   refuses an existing file; --engine-profile/--scenario are New Vegas statistics.
                                  #   Skyrim NPC_ (since 2026-10-24) is read from the schema decode, never through
                                  #   Fallout's template rules: ACBS/DNAM statistics, CNTO and nested LVLI declarations
                                  #   with declaringRecordFormId/declaringRecordPlugin, raw COED ownership, a GLOB chance
                                  #   as its declared value; direct NPC templates resolve Use Stats and Use Inventory
                                  #   only (Original Skyrim actors, DO NOT RE-INVESTIGATE), an LVLN template is reported
                                  #   unsupported; --seed also rolls DOFT (sourcePolicy skyrim-authored-inventory-default-
                                  #   outfit-v1), refusing a list with LVLF bits above 2 or an entry-level COED.
                                  #   ⚑ The GUI's inventory list shows less than this JSON since `3842b1a7e`
                                  #   (ActorInventoryRow): three columns, Item (the name, indented by nesting depth, a
                                  #   link to the record; no FormID), Count and Plugin, the file name of the item
                                  #   record's WINNING plugin, else the unknown-provenance label, never the defining or
                                  #   declaring plugin. Status, level, chance, flags, global, owner, condition and the
                                  #   declaring record are no longer shown, nor the three standing Skyrim notices
                                  #   (SkyrimAuthoredOnly, SkyrimDirectNpcTemplates, SkyrimPreviewPolicy). A generated
                                  #   preview lists its output in place of the declarations: the generated stacks, then
                                  #   the default outfit's, each with its generated count and the name and plugin of the
                                  #   first declaration of that item (its hex FormID when none declares it); the
                                  #   generation's notices stay. Preview level, seed, Generate preview, Show authored
                                  #   and Inventory rules sit in a collapsed "Preview generation" expander. Qualified by
                                  #   the foundation (2026-11-10) on a source-lifetime review, 85 focused cases and the
                                  #   portable and Windows builds; GUI acceptance is pending.
                                  #   ⚠ The generated Skyrim schema reads NPC_ DNAM's two 18-entry skill arrays as Count
                                  #   -1 (to the end): EsmSchemas applies SkyrimNpcSchema (as SkyrimWaterSchema for WATR
                                  #   DNAM), each only while the generated framing matches exactly.

# Archive commands (format-agnostic: Gamebryo .bsa, .ba2, and classic families, detected by
#   an ordered exact-arithmetic probe chain — several classic formats have weak or NO magic.
#   Redguard .ROB joins the chain: chunked "OARC"/"OARD" + an "END " terminator, segments tiling
#   the OARD body exactly; entries surface as NAME.3D and nothing in one is compressed.)
#   Fallout DAT1 (FO1 MASTER/CRITTER.DAT: BE, directory-first, 0x20 stored / 0x40 LZSS) and DAT2
#   ⚠⚠ DAT1 LZSS: a RAW block's length is the LOW 15 BITS of the header word, NOT the negated word.
#     Fixed 2026-09-06. The negated reading (which the ported falltergeist reference's prose and our
#     own synthetic tests both asserted) turns an 11-byte tail into a 32,757-byte block. Proven by a
#     full-archive A/B with the shipped extractor: negated = 19,578 extracted + 206 FAILED;
#     low-15-bit = 19,784 extracted, 0 failed. ⚠ 14,271 of 14,997 compressed entries contain no raw
#     block at all, so the bad path was almost never exercised — and a control drawn from arbitrary
#     entries scores 400/400 for BOTH readings. Only the 726 entries that DO contain a raw block
#     discriminate (726/726 vs 520/726).
#   ⚠ `archive find` defaults to -l 50 and used to print the TRUNCATED count as the total ("Found
#     50" for 1,950 matches). Fixed to report the true count and warn; still never use it for a
#     census without -l.
#   (FO2 *.dat: LE, 8-byte tail footer where dataSize == file length, zlib entries) — neither has a
#   magic, so both probes are pure arithmetic and are extension-gated to .dat.
#   Steam retail disc .sim + .sid (`Core/Formats/Steam/`) — pass the **.sim**, never a .sid: only the
#     manifest says which file owns which bytes. Magic 0x3FD04C1F; the record table is 32 B x N
#     ENDING EXACTLY AT EOF and N is DERIVED (`(len - (stringTableSize + 24)) / 32`), never stored.
#     ⚠⚠ String offsets are relative to **+16**, not the file start — an absolute read yields
#     plausible but WRONG names. Payload = AES-256: key is `<16-byte LEGACY depot key> || A8194D02
#     193CD03792937D27590AECBD`, the IV is the block's first 16 bytes **ECB-decrypted** with that
#     key, body is CBC. ⚠⚠ The 16-byte LEGACY key, NOT config.vdf's 32-byte Steam3 key (different
#     generations; 0 of 43 shared depots matched). Block = u24 size (INCLUDES the 16-B IV), u8
#     padSize (17..32 = IV + 1..16 pad), u24 chunkSize, u8 **flags** (bit0 encrypted, bit1
#     compressed — NOT a "method" enum). ⚠⚠ A compressed block is a PK local file header + **RAW
#     DEFLATE**, so a zlib-magic check scores 0 on a CORRECT decrypt; expect `50 4B 03 04`.
#     Listing needs NO key; extraction reads `depot_keys.txt` beside the .sim (never checked in).
#     New Vegas retail DVD: 431/431 files exact.
#   InstallShield 5 .CAB ("ISc(") — Redguard Disc 1's DATA1.CAB is the whole install (1,664 files,
#   481 MB) including the fxart/TEXBSI 3dfx art the Steam release omits.
#   CD images too: .iso (ISO9660), .cue + .bin (redump raw 2352). Data files list under their
#   ISO9660 paths; Redbook tracks list as audio/trackNN.wav and extract as 44.1 kHz stereo WAV.
#   ⚠ ISO 9660 extents are checked against the image (the sector source's SectorCount; an extent ending ON the last
#     sector is inside, as on the six Oblivion PSP UMDs): a file past it stays listed but carries
#     DiscFileEntry.ExtentPastImage, and Extract, OpenRead and ExtractToDiskAsync refuse it unread (flagged, not
#     refused at open: the shared media's Spider-Man PSX prototype SCED_02636.chd lists a BLANK.RAW past its image and
#     still opens); a directory past it, or over 16 MiB (Iso9660FileSystem.MaxDirectoryBytes; the largest of 104
#     volumes measured is 329,728 B), refuses the open before its buffer is allocated. Extract sizes its stream to the
#     entry and hands the buffer back uncopied (the unsized stream took the PS2 BoS MOVIES.CLP, 1,101,510,656 B, to a
#     peak near 3.0 GiB; DiscImageExtentTests.AnExtractionAllocatesTheFileOnce pins one allocation); it and
#     XdvdfsBackend.Extract refuse a size above Array.MaxLength with IOException. Census 2026-10-22: 0 of 35,371 files
#     flagged over the 41 ISO 9660 volumes of the corpus's CHDs, the DOSBox raw BINs clean
#     (TestOutput/bos-disc-extract-memory-20261022). ⚠ The bound is the whole image, not the data track: a CD file
#     running into its audio tracks reads them as data (one on the shared media's Apocalypse PSX disc, none in the
#     corpus). A BoS test reads a clump with BosClumpFile.TryOpen over IArchiveBackend.OpenRead and ReadSection, never
#     whole.
#   ⚑⚑ .chd — MAME's container, which is how EVERY optical original in the corpus is stored — is
#     read NATIVELY since 2026-09-09 (`Core/Formats/DiscImage/Chd/`), no chdman at run time. v5
#     only: 124-byte header, the Huffman+delta coded hunk map, and the codecs the corpus uses —
#     zlib (RAW deflate, no zlib wrapper), lzma (RAW stream, lc3/lp0/pb2, no props header), huff,
#     flac, and the CD-framed cdzl/cdlz/cdfl. Every hunk is checked against the map's CRC-16 and
#     the whole image against the header's raw SHA-1. A CD-shaped CHD carries a CHT2 metadata
#     record per track, so its Redbook tracks survive; a DVD-shaped one is a plain 2048-byte
#     image and also serves XDVDFS (the NV X360 and BOS Xbox discs mount straight out of it). XDVDFS bases,
#     each exercised by a corpus disc: 0 (BoS Xbox), XGD2 0x0FD90000 (New Vegas, Oblivion, Fallout 3 X360), XGD3
#     0x02080000 (Skyrim X360: 48 files; without the XGD3 probe only its ISO9660 README partition lists), XGD1
#     0x18300000 (both Morrowind Xbox discs); 0x1FB20000 and 0x2EE80000 unexercised.
#     ⚠⚠ A cdzl/cdlz hunk is [ecc bitmap][u16 sector length][sector data][subcode]: 2352-byte
#     sectors and 96-byte subcode are compressed SEPARATELY and interleaved back into 2448-byte
#     frames, and a SET bit means chdman STRIPPED that sector's sync header and ECC because they
#     were reconstructible — the reader regenerates them (`CdSectorEcc`, ECMA-130 Annex A over
#     GF(2^8)/0x11D).
#     ⛔⛔ cdfl SHARES NONE OF THAT and reading it the same way is silent corruption: its FLAC
#     stream starts at byte 0 (NO ecc bitmap, NO length field), the subcode begins wherever the
#     FLAC decoder stopped, and it NEVER strips ECC, so regenerating any overwrites good sectors.
#     Proved on the fixtures 2026-09-09: cdzl/cdlz hunk 0 opens `ff 00 93 …` (bitmap + length)
#     while cdfl opens `ff f8 79 18 00 09 2f 76`, a FLAC frame header whose CRC-8 over the first
#     seven bytes IS the eighth. libchdr agrees — cdzl/cdlz delegate to `cd_codec_decompress`,
#     cdfl does not. Battlespire's disc is 12,195 cdfl hunks of 38,645, so this is not an edge.
#     ⛔⛔ CD AUDIO IS STORED BYTE-SWAPPED. A CHD holds CD-DA as BIG-endian 16-bit samples, a
#     .bin as little-endian, so `ChdSectorSource` swaps AUDIO frames only (never data tracks).
#     Measured against chdman 0.289: a synthetic audio disc matches `extractraw` verbatim 0/400
#     and swapped 400/400; on Battlespire, data frames match verbatim 4/4 and audio frames only
#     swapped 7/7. Unswapped, every extracted music track is noise — and a pregap sector carries
#     the sync pattern ITSELF swapped (`ff 00 ff ff …`), so "it looks like a sync" does not catch it.
#     ⚑ PROVEN, not assumed: `ChdFileTests` decodes one fixture per codec and pins each against the
#     SHA-1 of the file it was made from; `ChdCorpusRetailTests` decodes real corpus images and
#     reproduces the image SHA-1 chdman recorded in the header (which the reader cannot see while
#     decoding), and compares one byte-for-byte against `chdman extractcd`/`extractdvd` output.
#   Redguard Disc 1 = the install tree incl. the 3dfx fxart the Steam build omits; Disc 2 = the
#   .SMK movies + 7 audio tracks; the Battlespire disc = data + 8 audio tracks. Staged under
#   the Redguard and Battlespire disc builds under Sample/Builds/ (Redguard's two discs share
#   one build, as `Disc 1 (Install)` and `Disc 2 (Play)`).
#   Plain PKZIP closes the chain (strong PK\x03\x04 magic + exact directory arithmetic): the TES
#   Travels J2ME JARs — a JAR *is* the install for those games — and Fallout Tactics .bos.
#   Dawnstar .lmp lumps: "-name-" + BE u32 offset + BE u16 length, the directory ending exactly
#   where the first payload begins and payloads tiling to EOF with no gaps.
#   Oblivion PSP GR.ARC: an OPTIONAL "A2.0" tag (the Jun 2006 beta has none), u32 count/dataStart/
#   nameTableOffset/nameTableSize, 16-byte records, 32-byte-aligned payloads, a NUL-terminated name
#   table ending exactly at EOF. ⚠ The untagged Jun 2006 revision stores payload offsets RELATIVE
#   to the data area; alignment is applied in RECORD space and the base added afterwards.
#   ⚑ An Oblivion PSP UMD image (.iso, or the DVD-shaped .chd under ../Media/<build>/) IS its build's install since
#     2026-10-15 (`4b735048`): `stats`/`list`/`show`, Explore and the world adapter read GR.ARC INSIDE the image
#     through `IArchiveBackend.OpenRead` (DiscImageBackend: a window over the file's sectors, DiscImageFileStream,
#     when the image has no raw sectors; anything else is extracted whole), never extracting the pack (up to 216 MB);
#     records and catalogs equal the extracted tree's on all six builds, Rhalta_2's map and model on 2007-1-31
#     (OblivionPspDiscRetailTests). ⚠ The catalog root is labeled by the image's file name (iND-TESTO310107.chd):
#     the image carries no build name.
#   ⚑⚑ Oblivion PSP TEXTURENATIVE pixels are SWIZZLED (`RwPspTexture`, `2380fdfe`; read in all six EBOOTs + verified):
#     bit 0 of the u32 at +0x60 (1 on all 19,801 retail rasters) = every level is stored in 16-byte x 8-row GE blocks
#     at its OWN row pitch P: byte (row y, column x) at ((y>>3)*(P>>4) + (x>>4))*128 + (y&7)*16 + (x&15). P == 16
#     is row order at any height; P > 16 with h % 8 != 0 is refused (none in retail). Name = 32 B at +0x6C, mask
#     name = 32 B at +0x8C (all zero on retail), +0x68 = the loader's filter/addressing word (kept raw). ⛔ BMT read
#     rows linearly until then and its pixel pins held scrambled images: palette/alpha/count checks are blind to
#     ARRANGEMENT; the control is the 2007-1-31 LegalScreen, legible only unswizzled. RWS effect-stream image
#     dictionaries (0x0023 / 0x0018) are LINEAR.
#   ⚑⚑ Oblivion PSP WORLDS in Explore > Maps (`e7b3d4bc`, phase 1; census + verifier TestOutput/oblivion-psp-world-census*):
#     a zone = a pack entry whose 0x071C registry declares a CZone (2/61/71/72/72/3 = 281); its CZone attaches ONE
#     rwID_WORLD (plain RW 3.7 BSP, no native data). ⚠⚠ The 0x0716 +4 word is a NAME string length (not a version word);
#     payload bounded by the u32 at headerLength + 4, then 0..3 'X'. 0x0704 entities: lead 0 or 0xFFFFFFFF, class then
#     GUID packet, 8-byte zero terminator; CSystemCommands 0 = attach GUID, 1 = RwMatrix (rows right, up, at, pos; ROW
#     vectors), collected across both system sections. Frame AS STORED: right-handed, +Y up, CCW fronts, v = 0 top
#     (legible sign text; never mirror). Textures bind by name, ASCII a..z FOLDED, as the game's find does (TEXTURE
#     BINDING block below; June 2006 binds in G, its loose NAME.txd, as on a fresh entry). RwWorldReader strict (tiling,
#     counts, BINMESH strips == list); OblivionPspWorld* adapter (map from above, markers, scene at spawner "1").
#     Assets maps a file to its zone through the leaf's LAYER SOURCE (assets preview rework B2): a build tree mounts GR.ARC
#     at the tree root, so a member's path has no pack segment (OblivionPspWorldDocumentSource.EntryForLayeredAsset). That
#     mapping names every member, zone or not, so it is the one adapter that is NOT exact: Open in Map Viewer waits for
#     the catalog. An image install shows GR.ARC as one leaf, so no zone has an Assets node there.
#     ⚑ `scene info|convert` reads a zone (`69a7c34a2`; OblivionPspZoneSceneModelReader, bmt.oblivionpsp.world)
#     from GR.ARC (by content), the extracted build folder (with --entry or --all) or the UMD image (--entry or --all):
#     OblivionPspZoneSource lists the catalog's zones (281 of 690 entries; the probe is the catalog's own rule,
#     OblivionPspWorldCatalogBuilder.DeclaresZone, registry at most 65,524 bytes) and returns the 3D view's document
#     unchanged, so textures bind through the whole pack (an extracted entry is refused). The sky dome exports at the
#     origin with isSky (owner card pending). ⚠ The GLB writer lowers Additive to transmission + emission (unlit,
#     uniform vertex color) or the brightness-alpha BLEND fallback, not to BLEND plus multitoolMaterialPresentation (the
#     direct SceneGltfBuilder path only); a reopened GLB with a transmission primitive under a sky node is refused
#     natively (Shared request S-1). OblivionPspWorldInstall.Open also takes a GR.ARC file.
#     `scene info` on a zone decodes its bound textures and resolves the writer's fidelity under the memory gate
#     without writing (the reader declares no pixel-free inspection; BethesdaSceneWorkflow resolveFidelity). Exports
#     from the extracted tree and from the UMD image are byte-identical and pass the Khronos validator with no error:
#     Shared's affine lowering (pin a0aa6aec) clears the validator's NODE_MATRIX_NON_TRS errors on the non-TRS
#     placement matrices, and OblivionPspZoneSceneRetailTests.Validator_AcceptsConvertedOriginalZones asserts no
#     error on rhalta_7, Rhalta_2 and Hub_3 of 2007-1-31.
#     ⚑ `815afdca7` (docs/formats/oblivion-psp-zone-instances-20261028.md): the 2D map's default picture is the
#     TOP VIEW of the 3D scene (OblivionPspTopView over WorldTopDown, lazily tiled; 64 px a unit halved while the finest
#     level passes 8,192^2 samples: 2007-1-31 40 zones at 64, 28 at 32, 4 at 16), scene.editor and scene.ceilings
#     hidden, both sides of CULLNONE atomics; the stored-color picture (oblivion-psp.surface) is the second layer of the
#     same exclusive group. The scene is the world and sky domes (instance 0, key oblivion-psp/zone/<key>/world,
#     GeometryElement) plus one instance per drawn placement, id = its marker's Element(ordinal), transform E, key
#     .../entity/<ordinal> when any drawn geometry carries 0x20, else the shared .../model/<GUID N>[/hidden][/ceiling]
#     (2007-1-31: 1,520 instances, 495 keys); a 3D click and a 2D marker name one element with one placement block. The
#     bare zone key stays the whole-zone document (export). ⚠ Sky-dome MODELS held by CSceneObject placements are drawn
#     at E in 3D and put in scene.ceilings by NAME (a drawn material's texture holds "sky": 0 / 24 / 22 / 23 / 23 / 0;
#     owner call 7.2 (c), Inferred): the enclosure rule selects a strict subset (0 / 24 / 19 / 20 / 20 / 0, missing the
#     RhaltaOb_6/7/8 cloud layers) and the resource names are empty. ⚠ A scene load now reads the zone's geometry: a
#     changed entry fails the scene load; catalog thumbnails frame by the geometry-free LoadSceneFramingAsync
#     (IClassicWorldSceneFramingSource) and load the scene only on a cache miss. ⚠ Marker headings atan2(at.Z, at.X)
#     (4,605 of 4,659 in 2007-1-31) show only through a footprint or icon in Shared's map. Thumbnail recipe v3.
#   ⚑⚑ Oblivion PSP TEXTURE BINDING READ in all six builds (2026-10-26 and 2026-10-27; investigators + verifiers;
#     docs/formats/oblivion-psp-texture-binding-20261026.md): a material binds ONCE, at its stream read, through
#     RenderWare's DEFAULT find (2006-11-21 EBOOT 0x20B390, 2007-1-11 BOOT.BIN 0x218370; 2006-6-9, 2007-1-31 and
#     2007-2-1 run masked-identical copies, 2007-4-27 another compile of the same rule, emulated; nothing replaces it)
#     with NO current dictionary (handler A clears it after each dictionary, 0xAD578 / 0xB3B54): every LIVE dictionary
#     NEWEST FIRST (Create links at the head), ASCII a..z folded, first match; inside a dictionary the LAST stored
#     raster first (AddTexture inserts at the head), but in G the FIRST stored (ZoneTXD's move, 2006-6-9 0xC9A80,
#     emulated). Live at a zone world's read: the zone's own dictionary (stored before its world, 61/61 and 71/71,
#     72/72, 72/72, 3/3; 2006-6-9's zones hold none); still-referenced class and UI streams loaded after the boot
#     streams (which ones is Open; BMT does not search them, and in the four packs that leave a name unbound no world
#     result depends on them: D3, D4); the PERSISTENT streams loaded once at boot and never released (2006-11-21
#     GlobalStream, Heads, Weapons, Effects, Body, Quests, 0x141DC0; 2007-1-11, 2007-1-31 and 2007-2-1 twelve,
#     0x14D80C / 0x14DEA8 / 0x14DF24; 2007-4-27 GlobalStream, PlayerAnimations, JournalDependant, Heads, Weapons,
#     Effects, Biped, ThirdPerson, Quests, 0x1C7378; 2006-6-9 GlobalStream alone, 0x131860, flag +0x18 of its smaller
#     stream object; each loader run as game code, its gates admitting all; 2007-4-27's owner-destructor release sites
#     are unread, and no 2007-4-27 binding depends on its tail); G, the oldest, filled only by ZoneTXD ('%s-%s.txd'
#     (old, new) when a zone is current, the purge flag clear and the pack holds it, else '%s.txd'; only 2006-6-9 ships
#     .txd files). ⛔ Every other zone's own dictionaries are RELEASED AND PURGED before the next zone's stream loads
#     (0x85D40 / 0x8BE0C), so a name only another zone holds binds NULL and draws untextured, AS IN THE GAME (in
#     2006-6-9 the previous zone's ZoneTXD textures stay in G until the PostPurge after the next zone's load):
#     2006-11-21 binds 50 of its 1,483 cross-entry references (Body: GlenpointOb_1 30, Glenpoint_5 20) and leaves 1,433
#     untextured (GlenpointOb_2/3/4 are AnticlereOb_2/3/4's worlds byte for byte with EMPTY dictionaries; RhaltaOb_7's
#     RP_Chain); 2007-1-11 binds its 30 (Body); no world result of the other four builds changes. Near misses: any-entry
#     first match (1,483), previous zone still live, oldest first (Heads); own entry only binds 0. BMT
#     (OblivionPspTextureChain, OblivionPspPersistentStreamTable, all six rows): a pack whose DIRECTORY SHA-256
#     (header + records + names; OblivionPspArchive.DirectorySha256) names a read build searches own, then the
#     persistent dictionaries newest first, then G; a pack outside the table (none in the corpus) keeps own + loose and
#     reports the rest (texture-unresolved, a warning, plus "this build's persistent streams are not read"). In a
#     COMPLETE chain (recognized, every dictionary and raster name read, no own dictionary sharing a persistent resource
#     GUID; retail: every zone) a name no live dictionary holds is Information (texture-unbound), never a first match;
#     an incomplete one reports the miss as unresolved, warns a binding past the unread part (texture-binding-uncertain)
#     and the document once (persistent-streams-unread). ⚠ Unbound rests on D3, a measurement (no non-zone,
#     non-persistent stream holds an unbound name; OblivionPspWorldRetailTests.UnboundNames_NoClassOrUiStreamHoldsThem
#     pins it for 2006-11-21, 2007-1-11, 2007-1-31 and 2007-2-1; vacuous in 2006-6-9 and 2007-4-27): add a table row
#     only with it. ⚠ 2006-6-9's zones bind in G, which BMT searches as on a FRESH ENTRY (the loose NAME.txd alone:
#     ZoneTXD 0x9B234 loads '%s.txd' with no zone current or the purge flag set). On the retail zone-to-zone changes
#     (purge flag 0) the game loads '%s-%s.txd' (each shipped one is the destination's set minus the source's) in front
#     of the previous zone's G textures, which the PostPurge after the synchronous load prunes: every copy decodes as
#     BMT's (1,039 world references, 23 placed keys), only the binding identity differs (native row
#     textures/zonetxd-fresh-entry, binding Assumed: no read path is known to reach 1_2_Crypt's fresh entry, and a
#     CEnemyBehaviour.PrisonGuard still live after 1_1_Prison would recolor 8 of its 10 warrior references; Open:
#     template streams across a zone change). ⚠ Placed models bind the same way (2006-11-21 3 effect keys, Effects;
#     2007-1-11 CharTestSix's 37 armor keys, 2007-1-31 and 2007-2-1 its 31, BipedArmour, 'Hrud' = raster 39, the LAST
#     stored of two, and 1, Effects2; the other 8 cross-entry RWS keys of 2007-1-31 / 2007-2-1, held only by other
#     zones, draw untextured), Assumed that no class or UI stream loaded after the persistent ones holds the name
#     (native row textures/persistent-binding: 6 of the 31 tail names of 2007-1-31 / 2007-2-1, 32 keys, have
#     CEnemyBehaviourLoot copies that decode differently).
#   ⚑⚑ Oblivion PSP PLACED OBJECTS in each zone's model (2026-10-19; binding verifier
#     TestOutput/oblivion-psp-placed-objects-re-20261016-verify/VERDICT.txt section 5 and corrections C1..C7;
#     docs/formats/oblivion-psp-placed-objects-20261019.md): 13 drawn classes draw their FIRST rwID_CLUMP
#     attachment, else the first 0x10 CLUMP of their first rwID_RWS (0x29/0x2A group markers skipped, the 0x23 PI
#     dictionary NEVER bound); AreaTriggerBox, ZoneTrigger, CPatrolPoint, CZone are data, CSkyDome the sky path:
#     each dome (0 / 10 / 20 / 22 / 22 / 2 a build, 562 atomics, none lit) is a scene root at the identity carrying
#     Shared's camera-centered sky presentation (the sky path 0x62474 sets the clone's root to the camera's translation,
#     identity rotation, the entity's matrix discarded; depth writes off; drawn first), its atomics at Lc in the sky
#     path's order: the dome is a CLONE (RpClumpClone 0x1D7F0C), whose list is in STREAM order (the stream read adds
#     at the head, the clone re-adds at the head), so in-place atomics draw in stream order, deferred ones in reverse
#     (LIFO flush 0x158124); unlit, no fog, CSimpleAnimation not applied. ⛔ A clump read straight from a stream walks
#     in REVERSE stream order: only the clone restores it.
#     world = [v,1] x Lc x E: Lc stops BEFORE the clump root (its stored matrix is DISCARDED), E = command 1 with w
#     forced to (0,0,0,1), scale kept, never transposed. ⛔ Command 4 != 0 hides at load EXCEPT CDoor, CRotator,
#     CPathFollower (reader 0x4C518 ignores it); a CSceneObject command 0 of 0 hides; hidden placements (and any atomic
#     whose STORED flags lack rpATOMICRENDER 0x04: none in retail, all store 5) are in the default-off scene.editor set
#     (22/22/40 retail). 0xA06 {a, b}: b 0 in place (CULLNONE iff a > 0) unless 0xA03 or a material alpha < 255
#     defers; 1..0xFFFF deferred (depth writes off) through table entry b; bit 31 set = the default callback; 0xA07
#     index >= 0 = emitter, no mesh. ⛔ Table entry 0 sets NO blend (0x1586AC only draws; VERDICT 5.4's "inherited
#     SRCALPHA/INVSRCALPHA" is wrong): a table-0 item draws with the previously flushed item's blend, unknowable
#     statically (240 atomics in 2007-1-31). ⚑ Tables 2, 3 (and the unused 5) draw ADDITIVE, Shared's
#     SceneAlphaMode.Additive (`69a7c34a2`, verified; docs/formats/oblivion-psp-blend-tables-20261028.md): entries
#     2/3 emit ALPHA(ADD, SRC_ALPHA, FIX) with DFIX 0xFFFFFF (0x158760; GU factor table 0x2EB000, fix table 0x2EB030;
#     emulated), entry 3 then stores the blend EQUATION word back to ADD (0x227050(4, 0): driver +0x14C = 0x34F7BC, no
#     dirty bit, so it shows only at the next blend change; 2007-4-27 sets dirty 0x200). Drawn additive: placed 117 /
#     1,804 / 2,899 / 2,931 / 2,931 / 265, dome 114 of 562. ⚠ The EBOOTs are PRX: driver addresses need type-A
#     relocation (0x34F670, not 0x4C338). ⚠ 2006-6-9 is another compile: entry 0 sets SRCALPHA/INVSRCALPHA itself and
#     entry 3 is REVERSE_SUBTRACT (0x138434; no retail atomic), drawn Blend with a warning; OblivionPspBlendTableRules
#     picks the column by the pack's persistent row (2007-4-27's entries 0, 4, 5, 6 Assumed standard). An
#     in-place-table atomic through entry 0 keeps the world's classes. Stated approximations (native rows): table 0
#     inherits the previous item's blend (drawn Blend); a subtractive particle (fx mode 2, 0x166ED8) flushed before
#     glows would leave the equation subtractive (emulated; retail occurrence open); the GE adds stored 8-bit values,
#     Shared linear ones into an sRGB target (about 10 to 15 of 255 either way); the source alpha after the texture
#     function is untraced; Shared draws every Blend before every Additive; dome glows draw with the zone fog on, placed
#     ones with it off (BMT draws no fog); in-place Blend atomics write no depth in Shared. The PSP start-view
#     thumbnail recipe is v3 (`815afdca7`: the split scene; stored v1 and v2 tiles are not served).
#     MatFX UVs at the identity, not a time of the UV animation (every 0xA06 callback runs the UV update 0x1561B8
#     first). Lit only with the GEOMETRY's 0x20, by the
#     lights with flags & 1, point lights by sphere overlap. Hub_1's 5 NaN normals read via
#     RwClumpNormalPolicy.AllowNonfinite. 2007-1-31: 1,448 placements, 3,814 atomics, 128 emitters.
#   Arena v1.04 FLOPPY INSTALLER ("Bethesda Softworks Install Utility V2.31"): open it by ARENA.H1
#   or ARENA.1 — the reader finds the other volumes beside the anchor and, only on a miss, in the
#   sibling directories of the anchor's parent, so a one-directory-per-disk image dump works.
#   ARENA.H1..Hn are ONE 96-byte-record directory (byte 0 = 0x08 dir / 0x02 file, +1 a 13-byte
#   NUL-padded name, +14 a 13-byte parent name, +27..+91 zero, +92 an LE u32 size) whose 106 file
#   sizes sum to 20,513,662 == the LE u32 in ARENA.TDS EXACTLY; ARENA.1..n concatenate into ONE
#   11,083,470-byte stream of [u16 clen][u16 ulen] + LZHUF blocks (the repo's LzhufCodec, a FRESH
#   tree and window per block). ⚠ clen COUNTS the ulen word — stride clen+2, NOT clen+4. ⚠ clen ==
#   0xFFFF = 10,000 STORED bytes with NO ulen word (42 blocks). ⚠ a file whose size is a multiple of
#   10,000 ends with an EMPTY block (clen 3 or 4, ulen 0) carrying the encoder's flush. 2,115 blocks
#   (2,069 + 42 + 4) tile the stream exactly and no block straddles a disk boundary; 106/106 files
#   extract, 97 byte-identical to the retail install. ⚠ `archive info` reports the RELEASE's
#   11,093,746 bytes (directory + data + TDS) via IArchiveBackend.ContainerSizeBytes, not the
#   8,160-byte ARENA.H1 the file system sees — a multi-file family must override that or it prints
#   the anchor.
#   Daggerfall CD ARENA2\PACKED.DAT: ARCH3D.BSA + DAGGER.SND, PKWARE DCL ("implode") — decoder
#   Core/Compression/PkwareDclDecoder (ported from zlib contrib/blast.c, zlib licence). u32
#   entryTableOffset, u32 directoryNameOffset, blocks from +8; 25-byte entries (u32 size, u32 0,
#   13-byte NUL-PADDED name, u32 firstBlock) then a 60-byte NUL-padded destination dir ("ARENA2")
#   ending exactly at EOF (10,436,188). ⚠⚠ A block header is 36 BYTES (0x491038, 0x4D2038, usize,
#   csize, csize, usize, 0x80000, a per-block dword, 0x549754) and the DCL stream is the csize bytes
#   AFTER it. The earlier "28-byte header + payload + 8-byte trailer" reading TILES IDENTICALLY
#   (36+csize == 28+csize+8) — and taken literally it decodes NOTHING on 134/134, because the bytes
#   at +28 are that per-block dword (ARCH3D's first is 0x91596081, LE "81 60" — the very bytes once
#   recorded as "not a bare DCL header"); only "stream at +36, csize-8 bytes" starves late, 5 to
#   1,037 bytes short, median 23.5, 0 of 134 completing.
#   ⚠⚠ Each block ENDS ON THE CODEC'S OWN END-OF-STREAM CODE and consumes csize TO THE BYTE (134/134),
#   so csize is VERIFIED from the payload, not merely bounding it. TWO successive notes got the code's
#   POSITION wrong: it is not absent (the first error, "2 flush bytes left unread" — an artefact of
#   stopping the decode at the container's declared size) and it does not "consume the last two bytes
#   exactly" (the correction, true on 14 of 134). Its 16 bits (1 + seven 0 + eight 1 = length symbol
#   15 base 264, extra 255 -> 519) END on the last byte: byte-aligned on 14 blocks, spanning the last
#   THREE bytes on the other 120, 0..7 unused bits left over (0:14, 1:9, 2:18, 3:24, 4:22, 5:14, 6:15,
#   7:18). Retail tails are that code at all eight offsets and nothing else (01ff/807f/c03f/e01f/
#   f00f/f807/fc03/fe01). ⚑ 104 + 30 blocks reproduce 27,143,532 / 7,661,766 bytes, md5 26d3e935… /
#   37c10bc7… — byte-identical to the installed ARCH3D.BSA and DAGGER.SND. That md5 is what SETTLES
#   the codec: the container tiling was already exact while the payload was undecoded, so tiling could
#   not discriminate. ⛔ The per-block dword is NOT a checksum (unique on all 134; CRC32/Adler/sum/XOR
#   of both the compressed and the plain block all refuted).
#   ⚠ All 134 retail blocks open 00 06 (RAW literals), so the DCL decoder's 256-symbol CODED-literal
#   table is exercised by no shipped byte — it is pinned instead by a hand-packed vector that codes
#   all 256 symbols and must decode to the bytes 0..255.
#   Brotherhood of Steel .CLP clumps (S8, `BosClumpBackend`; PS2 and Xbox): the CLMP magic and the slot table's CRC-32
#   (BoS block below) gate the probe; entries are the known asset name or `#XXXXXXXX` (a repeated tag's second
#   section `~1`; quote a `#` name in PowerShell and POSIX shells); `mesh info|convert --entry '#TAG'` reads a type-1
#   section. ⚠ A .clp inside a mounted disc image does not expand in the GUI tree (archive-backed leaves are refused).
#   Oblivion X360 (2006-2-13): NO archive at the root, in data\ or in Data2\. The ten BSAs sit ONE FOLDER DOWN
#     (data\Meshes\Oblivion - Meshes.bsa .. Data2\Voices Dialogue\Oblivion - Voices Dialogue.bsa), and Oblivion.ini
#     beside data\ names six ([Archive] sArchiveList, line 540: absolute D:\ paths, D:\data2 for Data2; Inferred to be
#     the six the game mounts, the xex's reader is not read). Since 2026-10-22 (ConsoleArchiveList) a Data folder whose
#     top level mounts no archive reads that list (its own Oblivion.ini, else its parent's; D:\ = the ini's directory,
#     each segment matched ignoring case and kept as spelled on disk): GameFileSystem.OpenDataFolder (list order; skips
#     logged as warnings only for a list naming D:\ paths), BsaDiscovery (DataDirectory = data\, the loose root) and
#     DataFolderIndex. The four Data2 twins of data's archives (SHA-256 equal) stay unmounted. List order, first wins,
#     is Assumed; the six overlap only in 6,694 voice paths, byte-identical. bUseArchives (539) is not read (Assumed).
#     Data2's LOOSE files mount after data's (AlternateDataFolders, Inferred): the [General] cache lists pair Data\x
#     with Data2\x (lines 5-6), and [General] names two movies only Data2\Video holds (CreditsMenu.bik line 59,
#     OblivionIntro.bik line 62). Data first is Assumed; the 29 loose paths both hold are byte-identical, and Data2
#     alone adds four movies. No ini, or a top-level archive: as before.
#   Morrowind Xbox BSA (2002 and GOTY): NAMELESS. When hashOffset == 8 x fileCount (87,632 = 8 x 10,954; GOTY 108,424 =
#     8 x 13,553; a PC TES3 BSA has 12n + names there), the 8n hash table follows the records and data starts at 12 +
#     16n, a non-ascending table or a record past EOF refused. Record i owns hash i (10,925 / 10,937 hashes are in the
#     PC Morrowind.bsa, every .nif/.kf/.dds name agreeing with the payload's magic). Since 2026-10-22 a request
#     resolves BY HASH (Inferred to be the game's lookup: the archive stores nothing else) (Tes3BsaHash: fold / to \ and
#     ASCII case; the first dword XORs the first floor(n/2) characters into lane 8i mod 32, the second XORs the rest
#     from lane 0 again and rotates right by each shifted character's low 5 bits; 13,809/13,809 PC pairs; near misses
#     swapped 0, no rotation 0, rotate left 0, half rounded up 6,604 = the even lengths, offset carried 3,020; a byte
#     from 0x80 sign-extended, Assumed, no retail path has one): FindEntry, ReadFile, FindPhysicalEntries and the
#     texture index (Tes3HashLookupIndex) never build a listing, and the old unknown_<16 hex> identity still resolves.
#     BsaDiscovery classifies the archive by its payloads (.nif/.kf meshes, .dds textures), so the world view and NPC
#     browser mount it. ⚠ The hash is weak: meshes\snow.nif and meshes\xvaw.nif share 0x682F16085ED0B384, and a
#     request for either reaches GOTY's snow entry (Inferred: as in game). Entries LIST under the names
#     Tes3ArchiveNamer derives from the build around the archive (BsaBackend, on the first listing under its lazy lock,
#     cached per archive; CPython mirror 3.9 / 4.9 s, the .NET time not measured): tier 1 = printable path strings in
#     the master's subrecords, the archive's NIFs, the .xbe files and Morrowind.ini, under meshes\ textures\ icons\
#     bookart\ and .tga/.bmp as .dds; tier 2 = x/.kf/.1st and icons\s\b_ twins plus the 2002 .xbe's constants
#     (CAUST%02d, the moon phases; the circle phases beyond the full one Inferred) and levelup\<class>; optional tier 3
#     (API only) = a PC archive's stored names. 2002 10,066/10,954 and GOTY 12,376/13,553 named (the package's Python
#     mirror's counts, pinned by MorrowindXboxNamesRetailTests), 0 conflicts, 0 that disagree with the PC; a hash two
#     candidates reach stays unnamed and is reported. Every name keeps its origin (file, record, subrecord, offset or
#     rule). Unnamed entries list as unknown_<hash>.nif/.kf/.dds by payload magic (a NetImmerse file whose first block
#     is NiSequenceStreamHelper is a .kf), so EVERY entry lists with an extension (2002: 5,161 .dds, 5,696 .nif, 97 .kf,
#     pinned by ThumbnailCoverageRetailTests; GOTY 6,233, 7,158, 162, the mirror's): the Assets tree classifies it by
#     name and the content sniff reads none (Gallery coverage below). Records stay as stored; `archive extract` writes
#     the stored identity. ⚠ Open: the first listing (the naming pass) cannot be canceled: IArchiveBackend.ListFiles and
#     EnumerateFilePaths take no token, so an Explore opening superseded during it runs it to the end. A failure the
#     namer catches lists by hash until the archive is reopened; an OutOfMemoryException is cached by the backend's lazy
#     value and rethrown on every listing.
#     ⛔ Near miss: every .xbe identifier token as a candidate names GOTY's snow entry "xvaw.nif".
#   `archive` is canonical; `bsa` and `ba2` are deprecated aliases of the same group.
archive list <file>                 # List files in an archive
archive extract <file> -o <dir>     # Extract archive contents (-c/--convert: BSA Xbox->PC only)
archive info <file>                 # Archive statistics (BSA flags or BA2 header, format-aware)
archive find <file> <pattern>       # Find files matching pattern
archive inspect <file> <name>       # Inspect one file's metadata + leading bytes
archive rawdump <file> <off> <len>  # Raw hex dump at offset
archive file-compare <a> <f> <e>    # Compare an archived file vs an extracted copy
# BSA/Xbox-360-only (emit a graceful note when handed a BA2 — BA2 is PC-only, no writer):
archive convert <file>              # Convert Xbox 360 BSA -> PC BSA (extract, convert, repack)
archive validate <file>             # Validate BSA round-trip (extract -> repack -> compare)
archive compare <fileA> <fileB>     # Compare two BSA headers/folder hashes

# Sprite commands (classic-game 2D art -> PNG; the `render` sibling for palettized formats)
sprite render <file> -o <dir>              # Decode a loose image to PNG frames
sprite render <archive> -e <entry> -o <d>  # ...or an entry inside an archive
sprite info <file> [-e <entry>]            # Frame count/sizes/offsets without writing PNGs
#   -g/--game auto|arena|daggerfall|battlespire: Arena and Daggerfall SHARE .IMG/.CIF/.RCI with different
#     codecs. auto sniffs the palette beside the source (ART_PAL.COL = Daggerfall, else Arena).
#   Palette resolution: embedded > --palette <file> > the format's own routing (DF IMG names
#     FMAP_PAL/NIGHTSKY/DANKBMAP/MAP.PAL for special screens) > PAL.COL > ART_PAL.COL beside the source.
#     ⚑ FMAP_PAL.COL decodes as FALL.EXE's travel map shows it (2026-10-21, `DaggerfallTravelMapPalette`, routed BY NAME in
#     `SpriteRenderPipeline` like COLOR.PAL): sub_CD367 (called at 0x9ABB6) shifts every component right by 2 into the DAC,
#     so the FMAP*.IMG region pictures and the world map's location dots share one decode (stored (220, 177, 177) shows
#     (223, 178, 178)). It is the one 8-bit source sub_CD367 gets: its four other callers shift 6-bit sources (map.pal, the
#     palette after a 64,000-byte picture) left by 2 first, so those reach the DAC unchanged, as BMT promotes them. Every
#     other .COL is still drawn as stored.
#   Battlespire .BSI: chunked images (BIG-endian chunk lengths) that carry their OWN palettes. Every
#     path (sprite render, browser, flats, mesh textures, model and scene documents) draws through the
#     HICL, decided in ONE place (Core/Formats/Battlespire/BsiDisplayPalette): texel t = HICL word
#     t>>1, shifted right one, x555, each channel bit-replicated (v<<3)|(v>>2) (Assumed: the game has no
#     8-bit value); the CMAP only for an image with no HICL (WHITE.BSI alone). Multi-image files are
#     labelled iNN_fMM.
#     ⚑⚑ EVERY TEXEL IS EVEN (0 odd values in 130,605,835 pixels, all 2,621 images): texel t reads
#     HICL word t/2, so HICL's 128 even slots cover every texel. ⛔ "HICL cannot render indices above
#     127" was wrong: slot k IS texel 2k.
#     ⚑⚑ HTBL = 32 ROWS x 128 x555 u16 (8,192 B; GAME.EXE RE + verifier, 2026-10-08): row 31 ==
#     HICL >> 1 on 2,517/2,517 (row 30: 3, the all-zero palettes); row r channel c = floor(H_c *
#     (r+1) / 32), H = HICL >> 1, on every sample (floor(c*r/31): 6 images). ⛔ The 2026-09-06 "16
#     tables x 256" reading is the NEAR MISS over the same bytes: each "table" is rows 2T and 2T+1 side
#     by side, and it is monotonic in luminance too, so monotonicity never discriminated.
#     GAME.EXE's 3D renderer (mode 0x10, x555, the only retail mode) draws u16 at HTBL + 256*(L>>9) + t,
#     L clamped 0..0x3F00, from the entry's LAST HTBL. ⚑ The 2D picture blitter sub_14E1C draws the
#     HICL too: all 101 call sites pass the picture's 256-aligned HICL, texel t reads the word at byte
#     t, shifted right one in the default `mode` (3). The CMAP the UI loader copies to +0x2A is never
#     drawn (read 2026-10-08).
#     ⚠⚠ CMAP IS HICL's COLOUR SET IN ANOTHER ORDER: all 128 HICL colours occur in CMAP (>> 1) on
#     2,618/2,620 images, at entry 2k on only 12,000/335,360 slots, so a CMAP render is a PERMUTED
#     picture. ⛔ The 74 images a coherence metric scored "CMAP more coherent" are metric artifacts
#     (their CMAP renders are washed out, flat or scrambled: WALL12, CONTROLS, L6SKY, HYES00); no class
#     of image (UI or other) uses the CMAP.
#     Lighting, haze, x87 truncation: docs/formats/battlespire-bsi-lighting-20261008.md.
#     ⚑ EXCEPT the world view (Explore > Maps, `render classic-world`; B10 2026-10-10): each mesh face draws HTBL row
#     L >> 9, L = min((b << 8) + A, 0x3F00) (b the plane byte at +1, A = trunc(clamp(LEVELS.TXT 7th token, 0, 16128))) plus
#     the level's LITD point lights registered as GAME.EXE does (list |P-O|^2 <= (r+R)^2; per face up to 5 whose sphere
#     reaches it, |n.(l-C)| < r, in front; float32 sum of I' - slope d^2, trunc, 5-light d^2 swap), each drawn flat A +
#     every light with d^2 < r^2; HTBL-less textures inherit the previous ramp in first-use load order. ⚑ Since
#     `c5ccfcdfc` (palette light Stage A) a source opened over a palette light registry (Explore > Maps, the capture)
#     draws it by Shared palette light programs (`Bs6ScenePaletteLight`): per PIXEL, one document per mesh (b an Int32
#     Face stream, the mesh-frame corner / 256 a Float32 Vertex stream, no vertex added: a plane owns its vertices) and
#     per sprite, each OBJD's placement node named `WorldScenePlacementName` (OBJD element id, top byte 11, ordinal 0)
#     and keyed to its record (its listed lights R^T (P - O), per triangle up to five registered ordinals; the record
#     registers every face where GAME.EXE registers each frame only below 0x3F00, which draws the same: the program adds
#     nothing at 0x3F00); the texture's own HTBL as the row table (32 x 128 x555, column t >> 1); the line's HAZE.nnn by
#     view depth (fog = trunc(k (start - z)) + 0xF80, level (fog & 0xF80) >> 7, from
#     `BattlespireEnvironmentSettings.Haze`); x555 bit-replicated; texel 0 keyed on color-keyed textures (BHDR +8 bit 0
#     of the entry's image 0, Assumed: the span routines' BHDR on a several-image entry is not traced) and every flat
#     (owner call O4); under water (the uncorrected eye's BS6 y strictly below the line's water level, 10,000 without
#     water) A 6,144, HAZE.666, far 1,024, start 8; player light off (O3). Solid color planes and stems no BSI.BSA entry
#     matches are not programmed: they keep their read color, unhazed, in both states (GAME.EXE's fill writer reads the
#     haze tables). The lighting row's `centroidCheck` reads the drawn document (`Bs6SceneLighting.CheckPlane`: each
#     triangle's Face stream, its record ordinals and its interpolated Vertex stream, the point inside the plane's face
#     sphere) and requires the baked rule's L at every programmed triangle's centroid (L1 14,641 plane placements, 0
#     differ). ⚠ Approximate: lit faces per pixel where GAME.EXE samples every 8 pixels, and their rows and the flats'
#     use float32 round-to-nearest where GAME.EXE runs 24-bit toward zero (BattlespirePaletteLightRetailTests prints the
#     measured difference, its oracle's light positions BMT's round-to-nearest ones; no variant-8 or flat row is called
#     exact until it is reviewed); mesh haze per pixel at the true depth, exact at constant depth up to the rounding
#     measurement (Shared's trunc(k (start - z)) rounded to nearest against GAME.EXE's trunc(-(k / w - c0)) toward zero,
#     the same test prints the level differences; GAME.EXE: per pixel pair on sloped spans); a flat hazed once at its
#     depth. A line whose HAZE.nnn does not read, a mesh the route cannot sample, or a read that does not check keeps
#     the unlit per-(texture, row) variants (`BsiDisplayPalette.FromLightRampRow`; row 31 IS the HICL image byte for
#     byte; one document per (mesh, rows)) and its notes say why; a source opened alone (no registry) keeps them too. ⚠
#     Assumed: LITD BRIT/RADI at obj+0x15/+0x21, no flicker, all LITD lit in record order; solid planes per row are NOT
#     applied; a level with no LEVELS.TXT line (L4_OLD) stays unlit. Exports, the Assets pane and the floor plan never
#     read lit. Not yet checked in the GUI; against a v1 capture receipt the gate entry battlespire-l1 refuses with
#     category `lighting` until a new baseline is accepted.
#   Redguard fxart\TEXBSI.###: the 3dfx texture sets (Disc 1 only — extract DATA1.CAB first).
#     Images run to a nine-NUL terminator; each is a 9-byte name + LE u32 body + BE-length
#     subrecords BSIF/BHDR/DATA/"END " (a still, DATA == width*height) or IFHD/BHDR/CMAP/DATA/"END "
#     (animated: DATA opens with height*frameCount LE u32 ROW offsets, so frames share rows).
#     415 files, 5,602 images, 55 animated; only those 56 carry a palette (6-bit VGA CMAP).
#   Redguard .GXA: menus/HUD/location art. IFF chunks (BE lengths) BMHD/BPAL/BBMP + "END "; BMHD
#     carries a LE u16 frame count, BPAL is a 6-bit VGA palette, BBMP is N frames of an 18-byte
#     header (form, width, height) + raw 8-bit pixels. 60 of 65 retail files decode (320 frames);
#     the other 5 use a compressed frame form flagged at header +10 and are reported, not guessed.
#     Two files (GXICONS, gui) write BBMP's length as the ABSOLUTE offset of "END " — accepted exactly.
#   Fallout .FRM (and the .FR0-.FR5 direction siblings): BIG-endian; the header is 0x3E bytes,
#     NOT the 0x3A its last field starts at - u32 version, u16 fps, u16 actionFrame, u16 framesPerDir,
#     i16 xShift[6]@0x0A, i16 yShift[6]@0x16, u32 dirOffset[6]@0x22, u32 frameAreaSize@0x3A, frames
#     from 0x3E. Frame = u16 w, u16 h, u32 size (== w*h), i16 xOff, i16 yOff, then the indices.
#     Directions sharing artwork share an offset, so only distinct runs render (labelled dN_fMM).
#     Version is 4 on all 4,928 retail sprites but ART\INVEN\OKNIFE.FRM, which says 3 and is laid
#     out identically - do NOT dispatch on the version word.
#   ⚠⚠ Fallout's FULL-SCREEN SLIDES SHIP THEIR OWN PALETTE, named by stem beside the art:
#     DEATH.FRM takes DEATH.PAL, the ending takes SEQ*.PAL. 17 of MASTER.DAT's 18 per-image PALs
#     pair with a same-stem FRM in the same directory (the 18th, ART\CUTS\SUBTITLE.PAL, overlays
#     cutscene video). COLOR.PAL is only the DEFAULT, for the 4,911 FRMs that ship no palette.
#     Rendering a slide through COLOR.PAL does not just shift hues, it SPECKLES: DEATH.FRM's sky
#     dithers between indices 104/118/201/239/244, which DEATH.PAL maps to five near-identical
#     pale blues but COLOR.PAL maps to two blues and three cycling whites. Mean difference between
#     adjacent pixels: 12.6 correct vs 99.0 through COLOR.PAL. A palette file is recognised by its
#     SHAPE (33,536 B = 768 + a 32x32x32 lookup cube), not by the name COLOR.PAL.
#   Fallout palettes are 6-BIT: the 255s are SENTINELS, so a range sniff calls them 8-bit and
#     renders everything 4x too dark. COLOR.PAL has 28 (index 0 = transparent, 229-255 = runtime
#     colour-cycling); a slide palette has just ONE, index 0. Cycled entries stay sentinel white:
#     0.21% of pixel bytes across the FRMs that actually use COLOR.PAL, 61 of them (1.2%) visibly.
#     ⚠ Do NOT count indices >=229 in the slides toward that - there they are real colours.
#   Palette resolution for archive sources: the image's own <STEM>.PAL, then the format default,
#     each looked up inside the source archive, then beside it on disk, then in the install's
#     SIBLING archives - Fallout ships one COLOR.PAL, in MASTER.DAT, so a CRITTER.DAT sprite can
#     only ever resolve it from a sibling.
#   Fallout Tactics .zar (--game tactics|ft, auto-selected by extension; loose or as a .bos entry;
#     `Core/Formats/Tactics/TacticsZarImage`, read off BOS.exe's own ImageZAR — read FUN_006f7d50,
#     rows FUN_006f8c50, decode FUN_006f9a10/FUN_006f9cd0): `<zar>` NUL + ASCII version (2..4) NUL,
#     u32 w/h @8/@12, u8 hasPalette @16, u32 count @17 (256), count x B,G,R,x @21, u8 shadowIndex
#     ONLY when version > 3, u32 dataLength, then the RLE block (data + length == file size,
#     839/839 gui ZARs; 31,127/31,127 tile-embedded). Per row until x == width: c = u8, mode = c & 3,
#     count = c >> 2 — 0 = count TRANSPARENT, 1 = count OPAQUE indices, 2 = count (index, alpha)
#     PAIRS, 3 = count ALPHA bytes at palette[shadowIndex] (shadow / outline strokes). Runs never
#     cross rows; count may be 0 (an empty mode-2 byte precedes a row that starts in mode 3).
#     ⚠ NOT zlib. ⛔ The four codec families the board once "refuted" were all run from the WRONG
#     OFFSET (1045): the shadow byte and the u32 length move the data to 1050, and the
#     2-bit-mode / 6-bit-count family IS the codec (controls: data @1045 0/839, correct 839/839).
#     ⚠ 4,534 of the tile-embedded ZARs are v3 and carry NO shadow byte — reading one scores 0/4,534.
#   Fallout Tactics .til/.spr (--game tactics|ft, auto-selected by extension, beside the .zar the ZAR
#     track shipped). Both are containers around the same <zar> RLE codec, so both decode to RGBA.
#   .til = `<tile>` v6..10 + `<tiledata>` v1 (readers FUN_006f04c0 / FUN_006f0740 in
#     C:\dev\phoenix\map\tile.cpp; writers FUN_006f03a0 / FUN_006f0ab0). Header: u8[3]
#     bounding_box_size, i32 x,y foot_position (SIGNED), i32 w,h image size, u8 type, u8 material,
#     then a VERSION-SHAPED flag word. `<tiledata>`: u32 count, then per image an embedded <zar> +
#     8 RAW BYTES, then ONE shared palette handed to every image (FUN_006f0da0). 29,957/29,957
#     consume the file exactly; 31,127 images; each image's own palette is byte-identical to the
#     shared one 31,127/31,127. ⚠ A ZERO count returns BEFORE the palette.
#   ⚠⚠ THE FLAG WORD IS NOT A u16 ON EVERY VERSION — and v8 is NOT the legacy form. The reader takes
#     a throwaway byte on every version below 9 and THEN branches: `if (v < 8)` a byte giving bit 0,
#     on v6 only a SECOND throwaway, then a byte giving bit 1; `else if (v < 10)` a FULL u8 — the
#     branch V8 TAKES; `else` a u16. Record lengths 34/33/32/31/33 for v6/v7/v8/v9/v10; retail ships
#     all five (1,485/4,479/1,850/11,250/10,893). The throwaway is 100 on all 7,814 sub-v9 tiles,
#     v6's second is 0 on all 1,485, and v8's flag byte is 0 on all 1,850.
#   ⚠⚠ A u16 reader DESYNCHRONISES 17,214 files (v9 11,250 + v7 4,479 + v6 1,485) and SILENTLY
#     MIS-VALUES 1,850 more: v8's throwaway+u8 spans the same two bytes, so those files still tile
#     and merely read their flags as 0x0064 = 100 instead of 0. ⛔ Do not fold the two into one
#     "19,064" figure — an exact-tiling check CANNOT see the v8 error; only the flag census can.
#   ⚠⚠ FLAG BITS ARE NOT CONTIGUOUS — Ethereal 0, Window 2, Cover 3, Climbable 4, NoShadow 5,
#     Invisible 7, "No Alpha" 10, Trellis 11, each fixed by the editor widget it binds to
#     (FUN_00642910 creates + FUN_00645b30 reads back + FUN_00645d30 writes out). Retail sets exactly
#     those eight plus unnamed bit 1 and NEVER 6, 8, 9 or 12-15 — which is what refutes the obvious
#     contiguous-0..7 reading (it predicts bit 6 traffic and no 10/11; the data is the opposite).
#   ⚠⚠ SAY HOW FAR THAT CENSUS REACHES: every set bit is on a v9 tile (215, bits 0-3 only) or a v10
#     tile (4,470) — v6, v7 and v8 set NOTHING (their legacy bytes are 0, and v8's flag byte is 0 on
#     all 1,850). So the contiguous-reading refutation rests on v10 alone and NOTHING here speaks for
#     the 7,814 tiles below v9. Bit 1 likewise is a v9/v10 flag (103+51), NOT a product of the
#     `v < 8` reconstruction path, which retail never exercises with a non-zero.
#   Type (u8) 0 Wall / 1 Floor / 2 Object / 3 Stair / 4 Roof; material (u8) 0 Stone / 1 Gravel /
#     2 Metal / 3 Wood / 4 Water / 5 Snow. ⚑ CONFIRMED OUTSIDE THE BINARY by the artists' naming
#     convention Set_Type_Material_Name: 28,606/29,572 (96.7%) and 28,311/28,932 (97.9%).
#     ⚠⚠ Material 5 scores 0/808 on that oracle — every Snow tile is NAMED "Gravel" — and is settled
#     instead by its PATH: 808/808 live under a Snow directory. A control that cannot reach a
#     population says nothing about it.
#   ⚠ 382 tiles carry a type outside 0..4 and 214 a material outside 0..5; ALL are v6/v7 and the
#     game's own switch tolerates them. Surface the raw value, never clamp.
#   ⚑ The 8 bytes beside each image are a per-image DRAW OFFSET and a multi-image tile is an
#     ANIMATION: FUN_00782530 picks record `counter % count` and adds its dwords to the draw x/y.
#     The art shows it too — the 11-image Generic_Floor_Water_GoopBubCENTRE renders as a bubble cycle.
#   ⚑⚑ THE MISSION GRID'S `<tile>` RECORD IS THIS HEADER — the "33-byte record with four unexplained
#     u32s" is a v10 header (10 B framing + 23 B body) and the dwords are foot_position + image size.
#     ⚠ The mission-side ranges (-40..352, 5..507, 5..581, 5..489) are CONTAINED IN the standalone
#     corpus's (-40..352, 5..507, 2..581, 2..489), not equal — they agree exactly on foot_position
#     (119 negative x included) and differ only in lacking the smallest images.
#   .spr = `<sprite>` v4 -> u32 sequences -> u32 `<spranim>` v1 headers, each stating the ABSOLUTE
#     offset of its `<spranim_img>` block. A block is version '1' RAW or '2' u32 inflatedSize + one
#     raw zlib stream; retail ships 1,586 raw and 3,025 zlib and 810 of the 918 FILES hold at least
#     one raw block, so a zlib-only reader rejects 88% of them. Body = four LAYER palettes
#     (base/skin/hair/tcol, FUN_0070b3a0) then per (frame, direction, layer) a present byte, i32
#     ox,oy RELATIVE TO THE FRAME RECT, and a palette-less <zar>. 918/918 walk; 4,611 animations;
#     842,176 embedded ZARs.
#   ⚠⚠ v1 iterates frame/direction/layer, v2 iterates LAYER/direction/frame — reading one in the
#     other's order desynchronises after the first present flag.
#   ⚠ A v2 block's COMPRESSED length is stored nowhere, so only its inflated body can be checked.
#   ⚑⚑ ELEVEN OF THE TWELVE SEQUENCE EVENT CODES ARE SOLVED (editor dialog FUN_00449300 binds a
#     caption to a callback; each callback pushes one constant into FUN_0070b7c0(seq, pos, value)):
#     -2 Anim Delay, -3 Anim Rate, -4 Anim Repeat, -5 Anim Goto, -6 Start Overlay, -40 Left
#     Footstep, -41 Right Footstep, -42 Weapon Fire, -43 Weapon Release, -44 Sound start, -45 Pickup.
#     ⛔ CORRECTS three earlier inferences: -44 is Sound start not Weapon Fire (-42), -3 is Anim Rate
#     not Anim Goto (-5), -5 is Anim Goto not Anim Delay (-2).
#   ⛔⛔ THE TWELFTH, "Special Key" = -1, IS INFERRED, NOT READ FROM THE BYTES. Its callback
#     0x0044ab30 (a LAB_ the Ghidra dump never decompiled; disassembled from the retail exe) prompts
#     "Type in Special Key List" (0x00898bbc), splits on "," and makes its ONE append call with each
#     element's AUTHOR-TYPED value parsed by 0x007a31ba. No negative literal exists between
#     0x0044ab30 and its ret at 0x0044ad8d; the only -1 is a "nothing selected" sentinel. The button
#     is an escape hatch for typing raw entries — -1 is OUR name for a code the game never emits
#     (0 of 7,043 retail sequences). Harmless, but never quote it as measured.
#   PARAMETER COUNTS come from the player FUN_0044e9a0 ALONE: -43 cursor+4, -5 cursor read FROM the
#     next entry, -4 cursor=0, -3 cursor+1 into the field the wrap resets to 0x42=66 then falls
#     through to default +1, -2 cursor+2, default +1. (The Anim Goto callback corroborates: it
#     appends -5 and then a SECOND, atoi'd entry — code and parameter, exactly as the player eats.)
#   ⛔⛔ DO NOT CLAIM "stepping by 1+params lands on the array end on 7,043/7,043" AS A FALSIFIER — it
#     cannot discriminate. Scoring 16 tables over those sequences, 14 land exactly and 13 of those
#     are WRONG (the ALL-ZERO table included; also -43 given 0/1/2/4 and dropping -5, -3 or -2).
#     Stepping by >=1 reaches an array's end unless an assumed parameter runs off the tail; only a
#     count on a code that occurs LAST fails (-4:1 -> 6,498; -6:1 -> 7,042).
#   ⚑⚑ THE CONTROL THAT DOES DISCRIMINATE IS THE FRAME AXIS: a non-negative entry is a frame index
#     and must be < its animation's frame count. True table: 9 of 64,316 out of range. All-zero 294;
#     -43:0/1 184; -43:2 148; -44:1 188; -3 dropped 117; -2 dropped 11. ⚠ It cannot reach -5 (its
#     parameter IS a frame index) or -43 given four.
#   ⚠ Those 9 are NOT all "authored off-by-ones": 5 sit exactly one past the last frame, 4 sit
#     FURTHER past. Four sequences are off-by-ones (LeatherMale DeathFireOverlay, RaiderFemale
#     StandClimbdown, JammingTower DeathBrokenOverlay, Calc Pillar ClosingIn); Wolf DeathFireOverlay
#     runs 0..29 over 26 frames and TribalMaleLarge CrouchAttackRifleBurst carries a lone 21 over 11.
#   ⚠ Anim Rate parameters run 10..122 (111 events, default 66) and Anim Delay's two are 900 and
#     1200 — two scales for two meanings. NOTHING states a unit; do not call them milliseconds.
#   ⚑ The SPRITE material enum is 19 values, not 8 (FUN_00444fb0; names in .rdata 0x898604-0x8986a8):
#     0 concrete, 1 brick, 2 metal_thin, 3 metal_thick, 4 ceramics, 5 grass, 6 plant_hard,
#     7 plant_soft, 8 dirt, 9 gravel, 10 rock, 11 mud, 12 swamp, 13 water, 14 rubber, 15 ethereal,
#     16 carpet, 17 plastic, 18 glass. Retail uses only 3 (829) and 0 (89).
#   `sprite render <x>.spr` writes every animation as <name>_a<NN>_<Anim>_d<NN>_f<NNN>.png;
#     -a/--animation <index|name substring> narrows it. `sprite info` prints a header summary plus one
#     row per animation (.spr) or per image (.til) — it does NOT decode a .spr's pixels.
#   Brotherhood of Steel .CLP (PS2): `sprite render <FALLOUTBOS.iso> -e DATA/HUD.CLP -o <dir>`
#     decodes every .tex section in a clump through the GS layout — CLUT 16x16 PSMCT32 CSM1,
#     pixels PSMT8 stored as PSMCT32 — labelled by the asset name the executable hashes
#     (bos_logo, 2202_desert_eagle) or tag_XXXXXXXX for the ~95% with no string name. HUD 130,
#     INV_SWAP 27, SFX 25, GLOBAL 140, ARMOR 92; 2,983 across the disc: 2,876 exact plus 107 whose
#     1,616-byte section carries a 64/96/224-byte zero pad after the declared payload (the unused rows
#     of one 8 x 8 PSMCT32 block; the game DMAs exactly +6 qwords, D2_QWC at 0x00138F38, so BosTexture
#     accepts a zero pad of whole qwords up to 224 and walks the declared bytes). ⚠ Near miss: a looser
#     rule also admits the two image-less SFX.CLP placeholders (1,472 zero bytes) and the clump render throws.
#     ⚠ A streamed <level>_T.CLP holds texture PACKS, not single textures, and yields nothing.
#     ⚑⚑ ALPHA FOLLOWS THE TFX AND THE BINDING MESH (OBJ-ALPHA investigator + verifier 2026-10-12, landed
#     `140bba4a`; docs/formats/bos-texture-alpha-20261012.md; BosObjectAlpha). TFX-0 sections
#     (352: HUD, inventory, SFX sprites, water; the sprite path's TEST GREATER 1) keep the GS convention: 0x80 opaque,
#     a*255/128, 0/255 on the 2 all-0 sections. Every object and actor texture is TFX 3 (2,631; HIGHLIGHT2, As = At)
#     drawn under TEST 0x507F5 = LESS 0x7F, so its alpha is TRANSPARENCY: At <= 1 opaque, 0x7F and up a hole, 1 - At/128
#     between. Exported alone it takes BosObjectAlphaTable's binding by tag: the 9 textures bound only to additive 0x48
#     meshes are normal (At/128), the 53 others bound to no 0x01 mesh opaque apart from holes (measured from the 55 DDFs
#     without the class-3 records the fix-up skips). ⛔ The old 0/255 "coverage flag" mapping was right only because the
#     2,242 all-1 TFX-3 sections hold nothing but 1 (they still export opaque); its scaled branch made an opaque body
#     (At 1) about 1% visible and a hole solid: 356 of the 389 graded TFX-3 sections export differently now. The Xbox
#     stores object palettes as a' = (256 - 2a) & 0xFF (2a on the 9 additive textures), read back before the rule.
#     ⚠ Icons that look DOUBLED are authored variant pairs, not a swizzle fault: no decoded
#     image has an exact vertical period, and every texture uploads at least w*h pixel bytes.
#     ⚠ `loading.tex`'s mirrored plates are likewise the stored pixel order, not the decode —
#     the same decoder renders bos_logo and the PS2 legal screen unmirrored and legible.
#   Today: Arena IMG/MNU/SET/CIF/DFA/CFA; Daggerfall TEXTURE.nnn, IMG (headered + 72 headerless
#     by SIZE table), CIF (plain + weapon animations), RCI. Multi-record output is labelled rNN[_fMM].
#   ⚑⚑ Arena GHOSTS/WRAITHS (GHOST1-6/WRAITH1-6.CFA, ArenaLightLevelTexels; READ + EMULATED, verifier binding,
#     TestOutput/arena-sprite-palettes-re-20261016-verify/VERDICT.txt): texel t applies light-table ROW t to the pixel
#     behind (0000:9546: out = LT[t*256 + bg], 66,592/66,592 px of real frames); 13 = the fog silhouette (16 zeros,
#     240 x 0x70 as 0000:AAA2 builds it at level load; ALL 256 x the fog color after a rebuild, which happens always in
#     fog (0x64) and outdoors once the clock leaves full day: ArenaDrawTableState.Rebuilt); 14/15 = 0x9E/0x9E ghost,
#     0x9E/0x9F wraith. ⛔ NOT row t - 1 (OpenTESArena's, and BMT's until 2026-10-19: 42,303 of 66,592 px; it is a
#     translucent FLAT's row, F bit 4, unused in retail). The preview has no backdrop, so it draws black at
#     ShadeAlpha[t] and 13 as opaque 0x70 (stated fallback, wrong for FOG.LGT, whose rows lighten); BuildDrawTable +
#     Composite give exact indices over a backdrop.
#   ⚑ Arena SUN.IMG / MOON01-02.DFA / STAR1-8.IMG ARE drawn (sky pass 0000:E41A, clear weather, plain blits, no light
#     row, no remap). The moons' index 4 (62% / 70% of their pixels) is a SKY DAC entry: the preview draws it as
#     DAYTIME.COL's night window (ArenaSkySprites: stored (0, 0, 34) = DAC 6-bit (0, 0, 8), which the verdict promotes
#     to (0, 0, 32); BMT draws every .COL as stored), never PAL.COL red.
#     ⛔ In play moon 2 never draws from its own frame (0000:E6CB decodes it to 0xCCAE, the pointer's address; all three builds) and moon 1 only when its top-left x is not negative: the Arena exterior sky entry under `classic map`.
#   Stormhold .cus (--game stormhold|sh, auto-selected by extension): the mobile block's only custom
#     image format. BE int32 w, int32 h, u8 key flag, u16 key colour, u8 palette count, then a 0RGB
#     4:4:4 palette and one byte per pixel; 12 + 2N + w*h == file length on all 37 retail sprites.
#     ⚠ The transparent slot is the FIRST palette entry equal to the key colour and is NOT always
#     slot 0 (it is 4 in two files, 2 in one). ⚠ wardenheads4bit.cus is 8 bits per pixel like every
#     other .cus — the name describes its colour budget. Multi-pose art is one horizontal strip
#     whose frame count lives in the game's tables, not the file.
#   Stormhold/Dawnstar maps (Explore > Maps, TravelsWorldDocumentSource, `3113efb3`): geomin.dat IS the world (37 maps,
#     80/80 links reciprocal) placed by the engine's edge rule (javap: N = y < 0 = column 0; the 19 x 19 hub centered on
#     a 35-cell edge, +8; codes 1..4 carve 1 x 5 passages from cell 17). ⚠ Interiors are GENERATED (java.util.Random,
#     id x 5,000 Stormhold / x 8,000 Dawnstar): no file holds a cell, so 2D layout only. Dawnstar's names live in
#     i.class, not data.
#   Raw 768-byte .PAL files are range-sniffed: all components <= 63 = 6-bit VGA (promote), else 8-bit.

# Classic (pre-Morrowind) commands
classic text <install-dir>                 # Dump authored text from a classic install
classic text <TEMPLATE.DAT|file.INF>       # ...or from one file (also TEXT.RSC / BOKnnnnn.TXT)
#   -s/--source template|inf|text|books|quests|all, -f/--filter <substr>, -l/--limit N
#   Arena: TEMPLATE.DAT strings + .INF on-screen text, riddles and door keys.
#   Daggerfall (pass DF\DAGGER or ARENA2): TEXT.RSC (1,408 records; 0xFF-separated variants
#   printed as "#id N variant(s)") + BOOKS (91 books, page by page; DOS code page 437 text —
#   BOK10000 is German with ü/ä/ö/ß) + quests (.QRC message text, each header summarizing the decoded program).
#   A single .QBN prints its decoded program (docs/formats/daggerfall-qbn-20261013.md): records named from the
#   symbol table, else QRC macros by hash, else what the install's data names them (L1="Daggerfall" for a permanent
#   place, P0="Lord Kilbar" for a FACTION.TXT individual: '=' and quotes, never ':'), else I/P/L/C/F/S labels. The
#   values are named from the files beside it (`b3936f3f`, DaggerfallQuestReferenceIndex): MAPS.BSA places by the
#   exterior's or the dungeon's own id (an id two locations share is listed, never resolved), FACTION.TXT factions
#   and individuals with EVERY name an id declares, DAGGER.SND sounds BY ID (the first entry wins: id 220 is entries
#   300 and 376), anim%04d.vid movies and s%07d.qbn quests. Ops 60 "play sound" (BMT's name) and 63 "add foe face"
#   read 2026-10-14; op 84's chance is slot 3's +7 (op 9 alone keeps the +5 word). Steam names 10 of 10 op 50 movies
#   and 30 of 30 op 8 quests (the 1.0 CD 9 and 30); of its 2,478 states 76 take a symbol-table name, 185 a QRC macro
#   and 2,217 a synthetic label (89%); Npc 50 and Place 29 records take a game-data name. Not named yet: classes,
#   creatures, items, people groups, faction types (FALL.EXE reads), nor the 1.0 CD's sounds (DAGGER.SND only inside
#   PACKED.DAT). ⚠⚠ The operand count is COUNT.DAT's (the loader overwrites the file's), and the QRC pairs by the
#   quest's OWN name only (P0B1XL08 has no text in game).
#   Redguard (pass the install root or ENGLISH.RTX): every line of dialogue/examine/menu text keyed
#   by the 4-char tag the scripts use (4,866 records, 3,933 voiced); -f matches tag or text.
video info <file> [-e <entry>]             # Geometry, frame count, fps, palette switches/blocks
video export <file> -o <dir> [--every N]   # Render frames to PNG (VID also writes its audio WAV)
#   Arena .FLC/.CEL (Autodesk FLIC, magic 0xAF12). A FLIC stores header+1 frame blocks — the
#   extra one loops back to frame 0 and is dropped, so decoded count == declared count.
#   ⚠ A DELTA_FLC word with bit 15 set and bit 14 clear sets the CURRENT row's last pixel and does NOT advance the
#   row (Delta-V D.EXE 18D1:0989, read + emulated; `1a982032`): advancing it pushed QT-BOTN.CEL's lines past its
#   canvas. Only QT-BOTN.CEL uses the word (6 times) among the 515 corpus FLICs.
#   PLAYBACK (`6fb283be`): a FLIC draws as the player of the game its source declares (FlicPlaybackRouting;
#   --player auto|format|arena on `video info` and `video export`). Arena's ACD.EXE fills a DELTA_FLC repeat pair
#   through 0000:77CE (A.EXE v1.06 and v1.04 the same bytes): from canvas offset o = y*w + x, odd o -> a, then
#   (2n-1)>>2 dwords of a b a b, then (2n-1)&3 bytes of a; even o -> n>>1 dwords, then 2n&3 bytes of a. Only a
#   source's ROOT entries take it: the CD's DEMOS\NCAA2 and DEMOS\DELTAV are other games' players (59 of their 71
#   FLICs would change; owner 2026-10-14: those demos are out of scope). Arena's 20: 13 files, 609 of 1,061 frames,
#   1,274 pixels. Daggerfall's and Battlespire's players fill a pair right. The strict route checks the loop-back
#   block on a FORMAT canvas decoded alongside: 8 of the 20 keep wrongly filled pixels through theirs and would be
#   refused on the player's canvas.
#   A COLOR_256 chunk is a PACKET RUN (u16 count; per packet a skip, a count (0 = 256) and that many RGB triplets) over
#   the RUNNING palette; the NCAA and Delta-V demos write partial ones (`34b62c36`). Chunk sizes round up
#   to even and the pad byte is NOT zero (size == even(6 + consumed) on 18,028/18,028 corpus chunks), so trailing bytes
#   are skipped, never checked. The strict media route declines a first palette that leaves entries unwritten (none
#   ships); both routes decode all 515 corpus FLICs identically.
#   The format's other picture chunks decode on both routes (`cf6c292e`): COLOR_64
#   (6-bit packets, promoted into the running palette), DELTA_FLI (a skip before every packet, as ACD.EXE and D.EXE
#   read it), BLACK and FLI_COPY. None ships (the 515 corpus and 48 Daggerfall demo FLICs carry types 4, 7, 15 and 18
#   only); any other type is passed over and named by `video info` and `video export`. ⚠ FALL.EXE and GAME.EXE read
#   DELTA_FLI with ONE skip per line; ACD.EXE's BLACK clears another buffer and it ends a frame on an unknown type.
#   Not reproduced: no shipped FLIC reaches them.
#   Daggerfall .VID: 17 movies, 320x200 (DAG2.VID is 256x200), 4,661 frames total. Frames paint
#   onto ONE persistent canvas; a full frame's run carries a value byte, an incremental frame's
#   run instead SKIPS pixels. Interleaved audio is 11,025 Hz 8-bit unsigned mono and exports as
#   <name>.wav beside the PNGs. ⚠ A VID frame shows for (header delay + its own delay) x 185 samples at
#   11,025 Hz (16.78 ms a unit): the audio blocks before frame k hold exactly that span on 4,470 of 4,661
#   frames (P58, MEASURED; FALL.EXE's player not read). ⛔ NOT milliseconds: the retired legacy clip read
#   them so and ran 16.8 to 35.5 times too fast. `video info` still reports a VID's frame rate as frames
#   over the audio's length.
#   Smacker .SMK (`643caa04`; docs/formats/smacker-presentation-20261016.md): header flag 0x2 is Y-INTERLACED and 0x4
#   Y-DOUBLED (⛔ the names were swapped until 2026-10-16); SmackOpen doubles the height only for Y bits exactly 2
#   or 4. A movie shows as its game's player shows it (SmackerPresentation; SmackerPlaybackRouting finds the game
#   from where the movie is, never from its name; `--player auto|format|redguard|battlespire`). RG.EXE ignores the
#   header and reads SYSTEM.INI [screen] SMK_interlace as its 0x5D9FB does (low 16 bits): non-zero = black lines
#   (stored row r on line 2r, line 2r+1 palette index 0), zero = every row twice. Retail Disc 1 and the demo ship 1,
#   the Steam depot 0; a missing key or section reads 0, and BMT takes that 0 when no SYSTEM.INI is found (RG.EXE
#   has no path for a missing file; owner call: the launcher's default is 1). Battlespire's GAME.EXE line-doubles
#   header 2 (chop2: its row copy 0x117AD) and 4 and shows header 0 (JUMP, ANCHORS, 640x480) as stored; any other
#   source follows the header. `video export` writes the presented frames (a 640x240 movie as 640x480; `--layout
#   stored` the stored rows) and `video info` prints both sizes, the mode and what decided it.
#   GUI (P58, P58b, P58c): Explore > Assets plays FLC/CEL, VID, SMK, BIK (and Van Buren's Bink .mve) and
#   Interplay MVE on Shared's native video surface through ONE strict decoder per format (Core/Media/Video/);
#   a decline is stated in the preview status, never played another way. Gallery posters come from the same
#   decoder (recipe bmt-video-poster/v5, which carries the FLIC playback, a Smacker movie's resolved mode, player
#   and SYSTEM.INI, as the preview's status line states them, and the bounded near-black search), and each tile's
#   description is cached beside its poster, so a cache hit opens no movie. Bink plays video only (no Bink audio
#   decoder). ⚠ A movie over 256 MiB (VideoPosterProducer.MaximumSourceBytes, the owner's ceiling since v5) gets no
#   poster and its tile says why: the Fallout 3 (330,884,112 B) and New Vegas (353,301,852 B) intros. A Bink 2 movie
#   (.bk2: Fallout 4 14, Starfield 36) is declined unread, "no Bink 2 decoder", on the tile and in the pane
#   (thumbnails wave 1, 2026-10-21).
#   Gallery coverage (thumbnails wave 1, 2026-10-21; docs/thumbnail-gallery-cache-adoption.md): when Explore opens a
#   source (only then; CLI, model and scene openings read no payload) a BSA entry listed without an extension is
#   named by its first bytes (DDS texture, NetImmerse/XnGine model, a NetImmerse 4.0.0.2 .kf left Raw, RIFF audio; an
#   XnGine .SND entry is audio unread; whole-entry reads, canceled with the opening): Daggerfall's numbered ARCH3D.BSA
#   (10,251 meshes, 27 MB) and a few strays (BLOCKS.BSA FOO, BS6.BSA C, BSI.BSA CEL; two TGAs in the 2011-2-15 New
#   Vegas X360 prototype's DLC BSAs, the largest 262,188 bytes). The Morrowind Xbox BSAs list with extensions since
#   2026-10-22 (Morrowind Xbox block above), so it no longer reads their 206 and 290 MB. An Xbox 360
#   3XDO/3XDR tile relays out through DDXConv, judged by the model reader's DDX gate verdict (NifDdxRelayoutVerdict)
#   on level 0: labeled approximate and never stored when level 0 is not exact; DDX tiles key on the DDXConv build and
#   NifDdxGate.RulesVersion. Format bytes DDXConv does not map (0x43, 0x86) and Oblivion's XDDO/XDDC are declined, on
#   the tile and in the pane. TGA/BMP/TIFF/JPEG/GIF decode through Magick.NET when name and content agree (sRGB, at
#   most 4096 on an edge).
#   ⚑ NIF MODELS in Explore > Assets (2026-10-27: `bc2b46cbf` preview, `4d59fcebc` tiles, `1d2af62bd` and `7983d86bc`
#   persistence, `79db4e8e4` model-family animation). A node NAMED .nif (AssetNifPreviewSource.IsCandidate: Model kind
#   and the extension) previews in the pane's native viewer through Model Tools' own adapter: one read of the selected
#   occurrence, bounded at 64 MiB, a NetImmerse or Gamebryo header required, then a NifBrowserService over its WINNING
#   loose folder or archive, so textures, external .mesh blobs, the canonical skeleton and the rigid sibling resolve as
#   in Model Tools > Viewer, for every NIF that viewer reads (big-endian files converted, embedded clips included); an
#   unresolved blob gives a partial preview that names the located, missing and failed counts. The viewer's Browse
#   button (a split button since `3842b1a7e`, "Load animation" before; its menu keeps "From model folder", shown only
#   when the catalog lists a KF, Load KF and Select Skyrim HKX) opens the Model animations dialog over the KF catalog
#   Model Tools lists (NifModelFamilyAnimationResolver: a skinned model, the nearest ancestor skeleton.nif naming every
#   skin bone, the .kf files under it outside nested families, at most 2,048, none when the family root holds over 8,192
#   entries; never an .hkx or .af, so Skyrim, Fallout 4, Fallout 76 and Starfield animations are not offered): a search
#   box over file names and virtual paths, each KF listed by its file name (its path below the family root when two
#   share a name), and the chosen KF bound from the model's winning source (path, size and source re-checked, 64 MiB
#   bound, no same-named fallback); with no catalog the button reports "No discovered animations available."; a new
#   selection cancels a pending load; embedded clips and the menu's manual Load KF picker are unchanged. In Model Tools
#   > Viewer the same button selects the Animation tab beside the model and focuses its new search box, which filters
#   the catalog list by relative or virtual path. The Browse routes, both search boxes and the dialog's new list are
#   read from the code (the foundation's batch used no desktop; GUI acceptance is pending). The viewer's Loop toggle
#   (`52285f1dc`; on by default, beside the timeline) repeats a clip that does not loop by itself from its start
#   and, when off, stops a looping clip at the end of its current pass; the clip's own loop, phase and frequency
#   never change (BethesdaViewerAnimationClockPolicy.AdvancePlayback). TILES
#   (AssetModelThumbnailProducer, one capture thread from the first model request): the same preparation captured
#   windowless at 96 px in straight alpha, the initial pose at time zero, equal-axis orthographic from above the
#   north-west (+Y, the model's front, toward the lower left; CreateModelThumbnailFrame). ⚠ REFUSED, the reason on the
#   tile, never drawn over a false backdrop: sky, water, an additive eye overlay, an alpha-to-coverage fallback, an
#   active ADT material and any blend but SRC_ALPHA/INV_SRC_ALPHA, additive or multiplying (some Fallout 3 refuse piles
#   and eggs multiply, ZERO/SRC_COLOR). PERSISTENCE (AssetModelThumbnailPersistence, in the application's one pixel
#   store and its dependency manifests; the store's limit is Settings > Thumbnail cache below): preparation runs afresh
#   on every lookup and digests every byte it
#   consumed (NifBrowserPreparationInputs: primary, skeleton, rigid sibling or its absence, external geometry, material
#   reads; a conflicting, failed or refused step admits nothing); the identity holds the tile rule, the code identity,
#   the winning source, path, primary SHA-256, that digest, size, scale, game and texture-source order, and stored
#   pixels are served only after every recorded texture read or miss matches by content (no size or date shortcut: a
#   same-size rewrite misses, a touched file hits). Stored only from a complete preparation (every external blob found),
#   complete texture reads and the canonical profile (NativeActorTilePersistencePolicy: 4 samples, HDR, the default
#   gamma-ACES transform, a session with no animation clip, speech, diagnostic or fallback), so a model with an embedded
#   clip keeps session artwork; any FALLOUT_VIEWER_* variable turns reads and writes off. `render model` (below)
#   captures the same frame from the command line. Accepted 2026-10-27: Fallout 3 barrel piles and Vertibird (preview,
#   tiles, reload, shutdown, disk hits after a restart) and Oblivion's bear and black bear (skeleton and head
#   companions, fresh-process disk hits; idle.kf chosen, played, paused, sought to 0.5 s, replaced). Every other game is
#   read from the code. Open: the refused blends, posters of animated models, other families, the default prop lighting
#   (it draws dark). Receipts: Multitool.Shared TestOutput/deadline-platform-20261024/bmt-assets-nif-20261027
#   (the preview) and bmt-model-tiles-20261027.
#   ⚑ MAP FILES outside an installed game in Explore > Assets (2026-11-11, `d7d77feea`; owner rules 2026-10-27 and
#   2026-10-28): a map file the 2D pane opens shows only the Open in Map Viewer card (provisional until the 2D load
#   finishes; a file it cannot open keeps its own preview). Exception: an Arena .MIF level or compressed .RMD
#   wilderness block keeps its 3D preview with the compact button; one the probes do not build (a raw city quarter, a
#   failed assembly) shows the card (or the no-preview line once the 2D pane refuses it) and is not re-probed while
#   selected. Inside an install nothing changes (a world entry's file is a card). Code:
#   Core/AssetBrowse/AssetPreviewRouting.cs (KeepsArenaLevelPreview, WhenProbesDecline, AfterReresolve, RoutesAgain),
#   AssetLevel2DOpenStates.cs, AssetMapTarget.cs; App/Tabs/AssetBrowser/AssetBrowserTab.Preview.cs (ShowNoPreview,
#   ShowMapTarget, RefreshMapTarget). Qualified by the foundation: both builds, 155 focused and nine original-game
#   cases, and START.MIF's textured top-view export; `4068a44ff` closes the map disposal and source-close retention
#   defect its review found (44 focused cases, both builds); the card, the first draw, rapid replacement and window
#   close are not yet checked in the GUI.
audio decode <file> -o <dir>               # Decode classic audio to WAV
audio decode <archive> --all -o <dir>      #   ...or every supported file in an archive (-e for one)
audio info <file> [-e <entry>]             # Sample rate, depth, duration, loop/text metadata
#   Arena .VOC (8-bit PCM; rate = 1000000/(256-timeConstant)).
#   Fallout 1/2 .ACM (Interplay ACM — `Core/Formats/Interplay/InterplayAcmFile`, ported from libacm
#     1.5, ISC; -e takes the DAT entry path, e.g. SOUND/MUSIC/01HUB.ACM, --all sweeps an archive).
#     EVERY ACM decodes to EXACTLY the header's value total: 2,511 in FO1 MASTER.DAT, 2,473 in FO2
#     master.dat, plus the 40 loose 22,050 Hz music files. The header's u32 total counts VALUES over
#     all channels; a block carries rows * (1 << level) values and the last block only the remainder.
#   ⚠⚠ THE HEADER'S CHANNEL FIELD IS WRONG on every speech and effect file that says 2 — 1,647 of
#     FO1's and 1,551 of FO2's declare stereo and NONE is. Two oracles outside the file: every speech
#     line ships a same-stem .TXT transcript, and words per second is conversational only read as
#     MONO (2.65 median vs 5.3 as stereo, over 1,538 + 970 lines); and 1,301 + 752 "stereo" files
#     carry an ODD value total, which no interleaved stereo stream can. The music really is stereo
#     (3-4 minutes a track; 7-8 read as mono). So the reader exposes DeclaredChannels AND an inferred
#     count (`InterplayAcmChannelProbe`: odd total -> mono; lag-1/lag-2 step ratio >= 2 -> stereo;
#     L≈R pairing <= 0.5 -> stereo, which is what catches MAYBE.ACM; otherwise mono) and
#     `AsInferred()` is what a player uses. ⚠ The two WIND loops read as mono on the probe alone —
#     nothing outside the file settles them. ⚠ A test that pinned the header's own count would pass
#     a decoder that plays speech at double speed.
#   Arena .XMI/.XFM (XMIDI) -> standard MIDI: 33 of each in GLOBAL.BSA, plus loose WINGAME.XFM;
#     General-MIDI and FM-synth arrangements retain separate _xmi/_xfm output stems. FORM/XDIR + CAT/XMID +
#     FORM/XMID with TIMB + EVNT. The AIL 2 driver was read and independently emulated (2026-10-16;
#     docs/formats/arena-xmidi-playback-20261016.md). One tick is FIXED 1/120 s: emit division 60 and ONE tempo
#     500,000 us/quarter, demote source FF 51 to text. The former instruction to pass source tempos through was
#     WRONG: they rescale only the driver's beat counter. Delay bytes each cost max(value, 1) ticks; 8n/9n notes
#     release after max(duration, 1), as 8n note 00. The 32-slot queue and four FOR slots follow the driver.
#     FOR CC116 count 0 loops forever; counted FOR c plays c passes; NEXT CC117 below 64 does NOTHING, not BREAK.
#     A jump resumes after the FOR, so earlier events on its tick play once. Default audio decode is --loop once:
#     intro + one pass, pending notes released even after NEXT. --loop passes:K (1..1000), markers (once +
#     loopStart/loopEnd), or stream (stored events, raw FOR/NEXT controllers) explicitly select another export.
#     A marker player must honor EVENT order: looping to the tick replays events ahead of FOR. FM synthesis and
#     game arrangement selection are not implemented. Bounded input/output expansion is refused cleanly.
#   audio info distinguishes stored length/duration, notes end, structural loops and the once-through export end.
#     SUNNYDAY.XMI stores 1,199,309 ticks but default export ends at 5,789 (48.242 s); the 1,193,520-tick tail is
#     unreachable in the game. OVERSNOW.XMI's first NEXT is 9,779, its last pending release 9,792. The CD's 107
#     sequences include demos (not driver-verified games); the binding driver corpus is 67 Arena files.
#   Daggerfall DAGGER.SND: -e takes a SOUND ID, --all writes every record (459 records, one
#   empty, id 220 used twice so those two files carry an index suffix). Headerless 11,025 Hz
#   8-bit unsigned mono; `audio info` with no -e prints the archive census.
#   Daggerfall MIDI.BSA (131 songs) and DAGGER\TEST.HMI: HMI-MIDISONG061595, decoded strictly as FALL.EXE plays it
#   and converted ENGINE-FAITHFULLY (owner ruling 2026-10-13; `28d0e9a8`; docs/formats/daggerfall-hmi-20261013.md).
#   `audio decode` (loose, -e NAME.HMI, --all) writes <stem>.mid, FORMAT 0, holding exactly what FALL.EXE's player hands
#   the driver (HmiPlayer; the straight play EMULATED message for message on 131/131 songs): division 60 at 500,000
#   us/quarter (1:1 ticks); a note-on carries a VLQ DURATION, released at T + D + 1 as velocity 0, before the tick's
#   events; consumed controllers and the FE 10..16 that play as text. ⚑⚑ LOOPS (S1, 2026-10-21, package
#   TestOutput/music-s1-hmi-loop-20261021; owner decisions D2 and D3: the .mid once, C6's choice B): `--loop` takes
#   XMIDI's vocabulary (XmidiLoopExport.Parse, then HmiLoopExport.From). Default ONCE: the intro and one pass, ending at
#   the FE 15 after the stop's releases (100 notes in 42 songs, the notes the jump's CC 108 cuts; the stop is the game's
#   own when the music changes, sub_697e3 -> sub_a2857 -> sub_ac0ed); the tail a looping song never reaches is gone
#   (SUNNYDAY ends at 5,789, not 1,199,310; OVERSNOW at 9,849, not 31,002). passes:K (1..1000): K - 1 jumps as READ from
#   FALL.EXE (sub_b1437/sub_b1521/sub_abe82: every track in index order, CC 108 on its channel, then its branch point's
#   restore pairs, each stored in the group's state array; ⚠ a restored CC 7 goes out with the PAIR'S INDEX as its
#   controller number, 0xAC098, none shipped; the tracks below the FE 15's resume ONE TICK LATE, read from the tick
#   routine sub_a07f7 and MEASURED on capture E's DRO, 58 songs), and ⚑ EMULATED by V-JUMP (2026-10-22,
#   TestOutput/re-batch-20261022/loop-jump: REPORT-from-journal.md, and VERDICT-from-journal.json from an independent
#   harness): FALL.EXE 1.07's player, its loop counters as stored, sends exactly the messages of S1's Python mirror of
#   HmiPlayer (hmi_s1_mirror.py; the C# was not run there, and its tests pin it to the mirror, every song's passes:2
#   file included) on 130/130 looping songs through three jumps (1,038,095) and ten (its passes 3..10 repeat pass 2),
#   the once/passes:2/passes:3 plays and the once and passes:2 .mid files too; six rival readings rejected (no seam 58,
#   no cut 45, no restore 103 songs, the other three on synthetic songs). Scope: A001 (A000's channel table; 12 songs on
#   A002), master 127 (LOOPVEC also 100), a fresh driver; no other device type and not master 128 (only a restored CC 7
#   reads it). The 1.0 CD's 161 sound functions are instruction-identical (masked), NOT emulated. The song text and the
#   CLI say "jump rules verified against FALL.EXE 1.07 by emulation". stream: the stored events straight through with
#   loopStart/loopEnd, byte for byte the pre-S1 file (for FE 13/15 the engine at counter 0; FE 11/16 the engine would
#   take). ⚠ markers is XMIDI-only: refused for an HMI song before anything is written. FOLK3 (no loop) plays to its end
#   in every mode; passes:K on it says the count does not apply. A counter reset to 1..254 plays once as forever, to 0
#   falls through (once plays to the end). Refused (none shipped), each naming what FALL.EXE would do: in once and
#   passes an unlinked loop counter and an FE 11/13/16 or other FE 15 reached; in passes also a counted counter, a
#   missing or off-tick branch point, CC 103/104, a zero-length loop, a restore of 0x6A, CC 103/108/119, an untracked
#   controller or a byte >= 0x80, and a track muted or ended at a jump. Every play is bounded as XMIDI's (1,000,000
#   messages, 32 MiB, 1,000,000 events), the refusal naming the bound and the most passes that fit (DUNGEON.HMI: 90).
#   ⚑ HmiPlayback.Messages opens with the INIT PHASE (HmiPlayer.InitPhase, tick 0): the 45-message driver reset
#   FALL.EXE's music start sends (Bc 7B 00, Bc 07 00, Bc 79 00 channel by channel, all but 9); renders consume it, the
#   .mid omits it (C6's reset choice A). Assumed (HmiPlayer.InitAssumption): the first song after the music starts. ⚠ A
#   track message is keyed by its event's PLAY ORDER (HmiPlayedMessage.Order = its index in HmiPlayback.PlayedEvents),
#   not by (track, event): a passes play replays an event. ⚠⚠ Channel groups play on the OUTPUT channel they claim in
#   play order (first free driver entry; entry 9 is the drums'), NOT the header's: 113 of 131 songs move. One CC 121 per
#   claim. ⚠⚠ CC 7 IS sent on channel 9 (the engine's skip tests the drum ENTRY's channel field, which is -1) AND drum
#   velocities are scaled by it (v x vol / 127, truncating: 7,777 of 15,279 change straight through; a fresh driver's
#   drum volume is 0, so 09.HMI's first kick goes out at velocity 0, Assumed: first song after driver init).
#   Master volume 127 (the music init) by default; ⚑ a loaded save applies 128 (S2b, HmiPlayer.LoadedSaveMasterVolume,
#   `--master-volume 128`): the player sends the engine's data bytes of 128 (2,236 once through over MIDI.BSA: 1,952
#   CC 7, 284 drum notes), the General MIDI render's device stage drops them, and the .mid writer REFUSES 128. --device
#   is
#   the HMISET.CFG driver type (A000 default): a listed A000 plays on A000/A001/A008, A002 on A002/A009, else exact
#   (TEST.HMI drops its FM-only tracks 2 and 11); `--all` skips and names a song none of whose tracks plays on the
#   device and converts the rest, and says the passes label once. `audio info` prints the song table (Drums (stored
#   stream), Loop, Loop end with the FE 15's track, counter and seam, Once through, Length) and the track table (with
#   each track's output channel). ⚠ +0xF4 is a run-time table, not a zero terminator. ⚠ An FE event sets the running
#   status, so a data byte after one is refused. ⛔ CC 108 in a stream makes FALL.EXE lose sync (0xA7B6A does not
#   advance): refused, with CC 106/107.
#   ⚑⚑ GENERAL MIDI RENDERS (S2, 2026-10-21, package TestOutput/music-s2-gm-renderer-20261021; owner decisions D1, D3):
#   `audio decode <HMI> --render gm` writes <stem>.gm.wav and <stem>.render.json (bmt-music-render/1, source-generated
#   JSON, LF) beside the .mid; --float = 32-bit float; once by default or passes:K; stream and markers REFUSED for a render
#   (when the first HMI song is met, before its .mid); Ctrl+C exits 130, no .partial left; an FM song renders on GM only
#   when asked, labeled "not the game's device for this song". GmRenderer (Core/Media/Music) with MeltySynth 2.4.1
#   (MIT): the playback's messages in the .mid's merge order, the Init phase first; tick t at frame round(t x 367.5)
#   half up, effective at the next 64-frame block; 256 voices, reverb + chorus, ONE master volume 0.29783106 (0.5 less
#   4.5 dB, C3-B, matched once to capture D on a 64-voice MeltySynth render of OVSN_127.MID), never normalized; tail to
#   0.5 s below -90 dBFS or 10 s. The GM DEVICE STAGE drops a channel message with a data byte >= 0x80 (DOSBox-X's MIDI
#   parser does). Bank: GeneralUser GS 2.0.3 BETA (32,319,396 B, SHA-256 9575028c...; its README says version 2.0.3,
#   2026-02-22) is COMMITTED at data/GeneralUser-GS/ with its LICENSE.txt and README.md (owner decision 2026-10-22,
#   package TestOutput/music-s2-bank-committed-20261022: License v2.0 allows it; the author's sample-provenance note is
#   in THIRD_PARTY_LICENSES), byte for byte (.gitattributes: /data/GeneralUser-GS/** -text), COPIED beside the exe into
#   GeneralUser-GS/ by each INNER build and added by the publish (GeneralUserGsDirectory, default data/GeneralUser-GS/;
#   a plain copy, never a hard link into the tracked file), SHA-256 pinned, NEVER downloaded; *.sf2 stays ignored but
#   for that file (a negation in .gitignore); a publish that finds no bank (a broken checkout) warns BMTGM001; a bank
#   missing beside the exe = a named refusal; GeneralMidiRenderRetailTests FAILS without it; every CI checkout carries
#   it (a plain blob, no LFS: 32 MB is under GitHub's 50 MB warning). ⚠ MeltySynth ignores SoundFont
#   modulators, NRPN (GDAY___D, GDUNGN4), CC 70 and SysEx, and keeps both voices of a key struck again while held
#   (FluidSynth releases the first; 118 of 102,608 note-ons in 30 songs): counted per render, with the voice limit.
#   Device classes (DaggerfallSongDevices; FALL.EXE 1.07 table A 0x1876AC, 1.0 CD 0x177570: slots 0-60 GM, 61-121 FM;
#   table B and 8 code pairs inferred): 71 GM, 59 FM; 21.HMI and TEST.HMI unclassified, rendered on GM and labeled.
#   GUI: Assets plays a GM or unclassified song's render (converted-PCM route; the status line names class, the synth
#   at its fixed -4.5 dB, bank, the game's master volume, span, peak, the player's volume, "not normalized") and an FM
#   song's FM render (FM PLAYBACK below); a non-FM song exports .mid or WAV + receipt with a whole loop count up to
#   HmiMusicExport.MostPasses; DMUS records get the same Play. Bucket-B GeneralMidiRenderRetailTests GATES OVERSNOW per
#   section within 1.3 dB of capture D
#   (127) and of capture C (128) on intro to bassoon, C's strings80 and song80 PINNED to their first measurement (-2.54
#   and -1.52 dB: the strings silent in both, 62-125 Hz -60.5 dB captured, -60.1 rendered; the rest is the two synths'
#   250-1,000 Hz balance, not the engine's), its 80 s within 0.25 dB of D (V-GM1), and passes 2 to 4 of a passes:4
#   render within 1.3 dB of D's own (V-LOOP-GM); ONE song reaches the 256-voice limit, GDNGN11 (its sustain pedal holds
#   161 notes; the next peaks at 154); the run of 2026-10-22 measured capture D sections -0.53 to +0.32 dB (song80
#   +0.015 dB), capture C -2.54 to +0.41 dB, passes 2 to 4 -0.53 to +0.59 dB.
#   ⚑⚑ FM CORE (S3 + S4, 2026-10-22, package TestOutput/music-s3s4-fm-core-20261022), WIRED since 2026-10-24 (FM
#   PLAYBACK below). Core/Media/Opl/Ymfm = a C# port of ymfm 81aec25's
#   YM3812 (BSD-3, Aaron Giles; each file keeps the notice and lists its changes): Ym3812 Reset/Write/ReadStatus/
#   SampleRate/Generate(Span<short>), one mono sample per 72 input clocks, ymfm's rshift 1, clip 32,767 and YM3014
#   round trip; a write lands at the NEXT sample. ⚠ 3,579,545 / 72 = 49,715.903 Hz: SampleRate returns ymfm's
#   TRUNCATED 49,715, 18 ppm off, so pace and resample with clock / 72.0, never with that integer. ⚠ Rhythm-mode OUTPUT
#   is REFUSED at the next sample (0xBD bit 5; NotSupportedException), its key-on bookkeeping and noise LFSR kept; the
#   OPN/OPM/OPLL/OPQ/OPL3 paths are not ported. Literal tables pinned by SHA-256 (FmTablesTests); 24 checks carried
#   from the prototype (15 rules, each with its near miss, and 9 goldens rendered by an independent ymfm model, their
#   xorshift32 streams pinned first).
#   Core/Media/Music: HmiOpl2Driver = BMT's ORIGINAL model of fmmidi.com (HMIMDRV.386 entry A002; rules D1-D14 = the
#   verified report's 1.1-1.13, TestOutput/re-batch-20261022/fm-driver-rules): HmiPlayback.Messages in (sorted by tick,
#   phase, order, sub; the Init phase to Boot, ONCE per driver), OplWrite(tick, index in tick, register, value, cause,
#   voice) out (boot writes at tick -1), HmiOpl2DriverLog counting every rule capture E never checked by name (A1 first
#   song [Assumed], A2 read and not validated, A3 ignored). The tables, initial state and banks come from the INSTALL,
#   never the repo: HmiDriverImage (container walk, SHA-256 a64e69c5...; the LAST A002 entry, an [Assumed] loader rule),
#   AdlibBank (MELODIC 7638fe6d..., DRUM b37a3d9c...; fn4's in-place conversion, UNMASKED, records 0-124; ⚠ 125/126
#   stay RAW, 127 is the file's 128th record); HmiOpl2DriverInstall.Load refuses a missing DAGGER, a missing file and
#   two case variants of one name.
#   ⚠ D7 kill slots 16-21 share bytes with voices 0-5's F-low shadow: LAST WRITER WINS. ⚠ CC 121 on channel c <= 8 sets
#   VOICE c's velocity to 127. ⚠ The drum modulator follows channel 9's MELODIC program; drum pitch = DRUM.BNK name
#   byte 2. ⚠ Bend flags are never cleared (steal order); the up-bend recomputes d from the new base. ⚠ V > 64 is
#   refused (the note-on and CC 7 TL forms differ there; no data byte <= 128 reaches it).
#   OplWriteTiming = the game's timer lattice: divisor 0x1234DC / 140 = 8,522, 16.16 step 56,173, song tick n at timer
#   tick ceil((65,536 n - a0) / 56,173), write k at + k w; a0 17,096 and w 33.47 us (25-38 us admitted) are capture E's
#   [Measured]; the 140 Hz registrant and w on hardware [Open]. ⚠ 213 writes fit one timer period: from 215 in one tick
#   the last writes land after the next serviced tick's first and the times go BACKWARD; what the game does there is
#   [Open] (fn0's busy discard, report 1.12?), so nothing serializes them: MeasureOverruns finds the pairs (FMOVER_S
#   none; 15FM, 29FM, FGOOD, FM_SUNNY of the 59 FM songs; 10 of the 131 songs on A002), and the FM render refuses
#   these and more (FM PLAYBACK below).
#   Bucket-B HmiOpl2DriverRetailTests pin FMOVER_S's 157,536 raw writes (passes:5; master 127 = master 128) at
#   e18feda3... and once (31,524) at ac817f28..., and all 59 FM-class songs once (message and write counts and SHA-256,
#   overrun pairs, largest burst; the emulated driver's census agrees on 59 of 59), recomputed from the validated
#   prototype.
#   ⚑⚑ FM PLAYBACK (2026-10-24, `3c64ae032`; docs/formats/daggerfall-hmi-20261013.md, OPL2 playback and export):
#   `audio decode --render auto|fm|gm|none` (none, the default, writes the .mid only; --float, --master-volume and
#   --loop passes:K apply to both renders). auto plays each song on its DaggerfallSongDevices class (FM on A002; GM and
#   unclassified songs on General MIDI); fm forces A002; an explicit --device is kept, and FM on any other device
#   (A009/OPL3 included) is refused, never substituted. FM writes <stem>.fm.wav and <stem>.render.json
#   (bmt-fm-render/1) beside the A002 .mid (none at master 128). FmRenderer: HmiOpl2Driver's writes paced on
#   OplWriteTiming.CaptureE (writes at or before time 0 before the first chip sample, later ones at the next chip
#   sample, at least one apart), the chip's own level 1.0 (no DOSBox gain, never normalized), dual mono; 44,100 Hz
#   through a 64-tap Blackman-windowed sinc (unity DC, the lower Nyquist cutoff) fed at the EXACT 3,579,545 / 72, or
#   `--rate native` (FM only) = the chip samples labeled 49,716 Hz. HMIMDRV.386, MELODIC.BNK and DRUM.BNK come ONLY from
#   the input's own install (HmiOpl2DriverInstall.LoadForSource: the source's folder, out of ARENA2, then DAGGER or
#   DF\DAGGER), checked against the SHA-256 allowlists; missing or unrecognized data refuses FM by name, never a General
#   MIDI fallback. ⚠ A song whose driver writes more than 213 in one tick (WritesPerTimerPeriod) or overlaps the next
#   tick is REFUSED ("busy-driver behavior is unproved"; a batch names and skips it): by the census
#   HmiOpl2DriverRetailTests pins (once, master 127; derived, not run) 11 of the 59 FM-class songs (12FM, 15FM, 17FM,
#   29FM, FBAD, FDAY___D, FEERIE, FGOOD, FM_SUNNY, FNEUT, FSNOW__B). GUI: Assets and DMUS records play an FM song
#   through the same render (once, master 127, 44.1 kHz; a preview whose span plus the 10 s tail allowance passes 15
#   minutes is refused) and export its A002 .mid or WAV + receipt with a loop count. Open: listening and V2/V3 audio
#   acceptance, real-hardware timing, OPL3, rhythm output.
#   RIFF/WAVE (Battlespire SPIRE.SND by NUMBER, a loose .WAV): `audio decode` passes it through (RIFF length
#   corrected); `audio info` prints format, data bytes, frames, duration, chunks and declared vs present RIFF length.
#   ⚠ The duration is the DATA chunk's (345 of SPIRE.SND's 370 entries carry LIST after it), not the file less 44.
#   Morrowind Xbox sounds (2002 and GOTY discs; effects and voices loose at the disc root, music in Data Files\Music;
#   Track I packages 9 and 10, 2026-10-22). None is in the nameless Morrowind.bsa (DDS and NetImmerse only).
#   ⚑ Effects and voices are .wav in XBOX IMA ADPCM (WAVE format 0x0069): 5,870 of the 2002 disc's 5,872 RIFF files and
#     7,151 of the GOTY's 7,153 (the other two, Media\choose.wav and move.wav, are PCM); mono but Dagoth\Hit_DU016/017
#     (stereo, dual mono). DECODED BY SHARED, never by BMT (Shared bab1bf0b): XboxAdpcmWave calls
#     WaveContainerReader.ReadXboxAdpcmAsync(allowShortDataChunk: true), then XboxImaAdpcmAudioSource's constructor,
#     which judges the block geometry and wants a whole block (its FrameCount, CompleteDataBytes and
#     DroppedPartialBlockBytes are the ones kept; its refusal comes back with the file named), then
#     XboxImaAdpcm.ValidateHeaders and DecodeBlocks. One path for `audio decode` (a 16-bit PCM .wav of the same stem),
#     `audio info` and the Assets pane (converted as a VOC is: Media Foundation opens the tag and has no decoder,
#     0xC00D5212). Layout: 36 bytes a channel a block (int16 sample, u8 step index <= 88, u8 0, then 32 bytes LOW nibble
#     first; stereo interleaves 4-byte words after both headers); 64 frames = the header sample + 63 nibbles; the 64th
#     nibble is 0 on all 5,216,342 / 6,323,594 channel blocks. ⚠ 46 / 57 files declare more data than they hold (whole
#     blocks): Shared's strict reader refuses exactly those, so the route opts in to the short-data compatibility.
#     Control, envrn\cave_wind.wav against its PC twin: 135,104 samples, best lag 0 of -4..4 at the start and the end (r
#     0.99997 / 0.99998 in 4,096-sample windows). ⛔ "r > 0.99 at lag 0" does NOT discriminate: 64 nibbles after an
#     unused header still score 0.996 there (best lag 1); the PC IMA reading (65 a block) drifts (r 0.21 / 0.05).
#     Shared's difference ((2n+1) x step) >> 3 equals ffmpeg's adpcm_ima_xbox sample for sample; shift-and-add tracks
#     the PC twin 0.02 dB better on cave_wind and is not taken (Open).
#   ⚠ A single-file `audio decode` whose WAV would land on its own input (-o naming the input's folder; full paths
#     compared, case ignored on Windows) is refused with exit 1 before anything is written: the conversion would replace
#     the original ADPCM or AIFF file.
#   ⚑ FOOT\dirtFOOT\runl2.wav (both discs) is AIFF named .wav (AiffFile: COMM/SSND, 80-bit extended rate, big-endian
#     signed samples; 1 ch, 12,722 frames, 16-bit, 44,100 Hz). Its 22,050 Hz PC twin matches every second sample at lag
#     0 with r 0.99884; read little-endian, r is 0.041 at lag 0 (0.050 at its best lag, 16). Converted for decode, info
#     and the pane (Media Foundation opens no AIFF under any name, 0xC00D36C4); AIFF routes BEFORE the VOC reader.
#     AIFF-C is refused.
#   ⚑ The 18 music tracks are WMA version 2 in ASF (0x0161, stereo, 44,100 Hz, 96,000 / 128,000 / 160,000 bit/s on 6 /
#     11 / 1): AudioContainerFormat names ASF bytes .wma (under .wav Media Foundation refuses them, 0xC00D36C4), the
#     tree lists .wma as audio and the pane passes it through; `audio info` reports the stream (AsfAudioHeader: the
#     WAVEFORMATEX from the header, duration and length from Shared's AsfAudioContainerReader; Morrowind Title.wma
#     114.380 s, which Media Foundation decodes to 5,036,032 frames). `audio decode` refuses WMA by name (the
#     cross-platform CLI has no WMA decoder), and `--all` names a WMA entry and counts it as skipped.
#   Redguard ENGLISH.RTX: -e is a 4-CHAR TAG (e.g. zbza), --all writes every voiced line as
#   rtx_NNNN_tag.wav (tag punctuation replaced). Same 27-byte PCM header as MAIN.SFX per line.
#   Redguard sound/MAIN.SFX: -e is a 0-BASED INDEX (the bank stores no names), --all writes every
#   sound as sfx_NNN.wav. Same IFF house style as ROB/GXA (BE chunk lengths, "END " terminator):
#   FXHD = 32-char banner + LE u32 count (118), FXDT = records of a 27-byte header (rate at +8,
#   length at the UNALIGNED +22, depth flag at +4) + samples. Mono; depth is PER RECORD — 105 are
#   16-bit SIGNED (unlike every other DOS game here), 13 are 8-bit unsigned — at 11,025 or 22,050 Hz.
#   Brotherhood of Steel _S.CLP: `audio decode <FALLOUTBOS.iso> -e DATA/C1/BAR/BAR_S.CLP -o <dir>`
#   writes every sound as NNN_name.wav, 16-bit mono, AT THE RATE ITS OWN VAGp HEADER DECLARES
#   (big-endian +0x10 — see the BOS block above for the census; no constant is right). BAR_S gives
#   34 files, "16000 Hz x12, 18000 Hz x17, 22050 Hz x5". ⚠⚠ The export STOPS AT THE SPU2 END
#   MARKER: decoding that block appends 28 samples of a constant +28,672 (a click) to every sound,
#   and no peak/RMS/clipping/frames-%-28 check can see it. Frame counts come out as exact multiples
#   of 28. `audio info` prints the census with each sound's SPU2 pitch ((rate << 12) / 48000, the
#   engine's own formula at 0x0019AA18). ⚠ A .CLP that is not a resident bank reports the clump
#   parser's reason, never falls through to the VOC reader.
classic exe <A.EXE> [-o <out>] [--info]    # Unpack the PKLITE-compressed Arena executable
#   Retail A.EXE: 174,021 -> 304,624 bytes. Holds province/race names, item + city tables.
#   Arena saves (`Core/Formats/Arena/ArenaSaveGame` + `ArenaSaveEngine`; no CLI route yet; fixtures are the
#     real SAVEGAME/SAVEENGN.00/.01/.02 in the data root — one playthrough, .00/.01 in START.MIF, .02 in MAGE6.MIF).
#     SAVEGAME.NN = 166,631 B of six PLAINTEXT blocks tiling exactly, each anchored by an EXTERNAL oracle:
#     0x00000 64,000 screenshot (320x200 8-bit, the save-slot menu; retail P1.IMG at rows 147-199 at 94.298%) ·
#     0x0FA00 768 palette == PAL.COL[8..776] >> 2 on 768/768 (6-bit; promote << 2, 0x3F -> 0xFC) · 0x0FD00 3,559
#     state (raw residual; known: level name 0x1048C 33 B NUL-TERMINATED WITH RESIDUE — .02 reads
#     `level1\0evel 1\0`, read to the first NUL, never trim; .INF 0x104AD 13 B; 64 x 0xFF at 0x104BA; a VERBATIM
#     61-byte MHDR payload at 0x1053A parsed via ArenaMifFile; .MIF name 0x10577) · 0x10AE7 MAP1 + 0x18AE7 FLOR
#     planes (128x128 u16 LE, 256-byte pitch, ODD offsets — cells 50..127 read 0xE000 9,984/9,984 there and
#     9,984 exceptions one byte later; fills 0xE000 / 0x0000; live = MHDR width x depth, 50x50/50x50/25x25) ·
#     0x20AE7 32,768 raw DOS memory 0x0000-0x7FFF (RawMemoryImage, unparsed). Oracle: .02 == MAGE6.MIF L0
#     625/625 on BOTH planes; .00 == START.MIF L0 FLOR 2,499/2,500, MAP1 2,419/2,500 (transposed: 525/1,545).
#     ⚠ The 81 MAP1 deltas are all on 0x8000-flag cells but are NOT "door toggles preserving the low byte":
#     41 gained bit 0x0200 with the low byte kept, 31 cleared to 0, 9 appeared from 0 — a per-delta assertion of
#     the first reading failed on cell 302. ⚠ START.MIF is ONLY loose, MAGE6.MIF ONLY in GLOBAL.BSA.
#     ⛔ NOT XOR-encrypted — refuted by the external oracles above, NOT by a key scan (the k=1..512 scan cannot
#     recover a planted key on the dense regions); Arena's .INF cipher (ArenaInfFile) is unrelated.
#     SAVEENGN.NN (17,983 B): 3,664-byte head + 1,054-byte records, 13 whole slots + 617-byte zero tail;
#     populated = the 8 bytes at +40 == +48 AND non-zero (⚠ the equality alone fires 11,668x) — a whole-file
#     scan returns exactly 3,664 + k*1,054, k=0..5, in every retail file; .02's slots 6/7 hold one non-zero byte
#     each and are NOT populated. No count field, no creature ids, no 40x19 sub-array, head meaning unknown:
#     head/records/tail are raw bytes.
classic mesh info <archive|.3D|dir> [-e X] # Mesh archive summary, or one mesh's
                                           #   points/planes/triangles/textures/polygon census
#   Redguard .ROB: -e is a SEGMENT NAME (with or without the .3D the archive views append). A ROB
#   is one location's objects — 41 retail archives, 5,870 segments (1,203 empty placeholders),
#   4,667 uncompressed .3D meshes. Read with Redguard's 8-byte plane header.
classic mesh export <archive|.3D|dir> -e X -o <dir>  # One mesh -> GLB (half turn to glTF Y-up;
#   one primitive per texture). Daggerfall ARCH3D.BSA: -e is an OBJECT ID; textured when ARENA2's
#   TEXTURE.nnn + ART_PAL.COL sit beside the archive. Retail: 10,251 records (10,109 v2.7 / 134
#   v2.6 / 8 v2.5), 10 ids repeat.
#   ⚑⚑ CHIRALITY IS READ FROM ALL THREE ENGINES (RE-26 FALL.EXE, RE-27 GAME.EXE, RG-C1 RG.EXE, 2026-10-06;
#   docs/formats/xngine-display-chirality-20261006.md): each displays its native frame (+X right, +Y DOWN,
#   +Z into the screen) RIGHT-HANDED. ⛔ So the old Y flip alone, (X, -Y, Z) with each triangle's corners
#   swapped, wrote every Daggerfall, Battlespire and Redguard mesh as the MIRROR IMAGE of the game's, and
#   so did the cut-1c reader. Since 2026-10-06 one rule serves every XnGine game, in the reader and in this
#   export: the half turn about X, (X, -Y, -Z), normals likewise, faces in STORED corner order, no swap.
#   ⛔ A symmetric fixture, the outward-winding check, Battlespire's 7volc ring and per-object fits cannot
#   see chirality; a chiral synthetic through the writers and Hop F's legible text can.
#   Battlespire 3D.BSA / 3D.BS6 / loose .3D: -e is an ENTRY NAME (omit for a loose file). Those
#   meshes use a 10-BYTE plane header though they also say "v2.7" — the layout follows the game,
#   not the tag. Textured through BSI.BSA since 2026-09-08 (a plane's dword at +2 is a base-40 BSI stem); the
#   stem takes GAME.EXE's first-match entry, see the mesh-texture lines under `classic level` below.
#   Redguard .3DC (147 loose files): an ANIMATED mesh — same 64-byte header and plane list as a .3D,
#     but the geometry is a STACK OF POSES named by a frame table, so it is routed BEFORE the .3D
#     path. ⚠ A .3DC parses as a .3D with no error and returns the WRONG points: the header's
#     +48/+52/+24 offsets are frame 1's, not the mesh's. Header +20 gives the frame block (64 on
#     147/147) whose dword 0 is the table offset (88) and dword 2 the length of one unaccounted
#     region; the table holds nframes records of 3 dwords (110 files) or 4 (37) —
#     (vertexOffset, normalOffset, planeDataOffset[, unknown]). Frame 0 is an int32 KEYFRAME; later
#     frames are int32 poses (the same 37) or int16 deltas ADDED TO THE KEYFRAME (110, never
#     accumulated). Accepted on EXACT TILING, never on the header Radius — a 228-pose mesh matches
#     that by chance. Info prints the frame count and kind, the flags, key frame, shift, cell index and the UV recovery;
#     export writes frame 0 TEXTURED (since `f14e01917`: the width, key frame, shift, normals and UVs are RG.EXE's, see
#     "Redguard .3DC READ" under `classic map`; the "unaccounted region" is the face query's cell index and the fourth
#     record dword is stale).
classic block info <BLOCKS.BSA|dir> [-e NAME]   # Daggerfall block archive census, or one block:
#   RMB = sub-blocks (building type/quality/position/rotation, exterior+interior object sets),
#   RDB = object lists (models/flats/lights/actions) + model references.
classic block export <BLOCKS.BSA|dir> -e NAME -o <dir> [--scale N]  # A TEXTURED GLB of the whole
#   block (both RMB and RDB) plus PNGs: the RMB automap (64x64 building codes) in FALL.EXE's town automap colors
#   through the PAL.RAW beside BLOCKS.BSA by default (`3ad7b93d`; `--colors diagnostic` the hues), the diagnostic
#   ground grid (16x16 tile records; scenery dots); RDB top-down plan. The GLB needs ARCH3D.BSA beside
#   BLOCKS.BSA, i.e. a real ARENA2. ⚑ Unlike Battlespire's level export these are TEXTURED, because
#   TEXTURE.nnn is decoded and BSI.BSA is not (B0000002.RDB: 46/46 placements, 86 materials).
#   Retail: 920 RMB / 187 RDB / 187 RDI + "FOO" (a stray DOS dir listing). RDB width x height is
#   the number of object LISTS, not spatial cells — objects sit inside one 2,048-unit block, ⚠ with
#   7 STRAYS reaching 2,712 (measured X 0..2,064, Z 0..2,712 over all 187 retail RDB blocks; the
#   game-daggerfall board records the strays, this line used to drop them). ⚠ Y spans
#   -4,608..3,009 because dungeons DESCEND, so RMB's non-negative square does not transfer.
#   ⚑ All 22,961 modelled RDB objects resolve their ModelIndex to a numbered mesh id — used
#   DIRECTLY as a slot number into the block's 750-entry reference table, never scaled.
# ⚠⚠ ROTATIONS ARE 2,048 UNITS PER TURN (512 = 90 deg), so a stored value is DIVIDED by 5.68889.
#   DaggerfallBlockSceneAssembler MULTIPLIED until 2026-09-06 and skewed every rotated sub-block by
#   32.36x. Three retail populations settle it: the 9,005 RMB sub-block rotations take EXACTLY the
#   four values 0/512/1024/1536; 92.07% of the 236,250 per-model rotations lie in [0, 2048); 96.0%
#   of the 22,961 RDB Y rotations are multiples of 512 (X and Z zero on 97.9% — models stand up).
#   ⚑ Settled by each block's own 64x64 AUTOMAP, which is independent of the placement fields: on
#   the population rotation actually MOVES, 2,048/turn puts 32/32 models on a built cell while
#   63.28/turn manages 5/30 — WORSE than no rotation at all (17/32). ⚠ On the whole corpus the gap
#   collapses to 0.86 vs 0.80, so only the affected population discriminates. ⚠ That oracle cannot see
#   the SIGN (both score 32/32), and neither can a block-containment check of rotation alone (0.9997 for
#   both signs; "no rotation at all" 0.9971, the wrong scale 0.9946).
# ⚑⚑ SIGN AND FRAME ARE READ FROM FALL.EXE (RE-26, 2026-10-06; 1.07 + the 1.0 CD, capstone + unicorn;
#   docs/formats/daggerfall-fall-exe-scene-placement-20261006.md): build_rotation_3x3 (0x137000) builds
#   Rz(Z) Rx(X) Ry(-Y) on the native frame (+X right, +Y DOWN, +Z forward): Y NEGATED, X and Z not,
#   applied Y then X then Z. Emulated over all 22,961 retail RDB placements: Ry(-Y) 22,961, the unnegated
#   Y 11,587 (failing exactly the 11,374 with Y % 1024 != 0). ⛔ The sign used to "follow Battlespire's
#   measured raw-angle convention", which was wrong too (GAME.EXE negates Y the same way, RE-27).
#   ⛔ Per-object and symmetric-model checks are blind to it: fitted alone, each wrong placement is a
#   rigid map, only turned by 2Y. RDB positions are placed with nothing negated (0x366B1..0x3670D). RMB:
#   the sub-block POSITION is the engine's one reflection (Z = Z0 - slot.z about the block's FAR edge,
#   sub_1E854 0x1E88E..0x1E8C1); model offsets turn by Ry(-yaw) (sub_8302D) and are never reflected.
#   The engine shows its native frame right-handed (the mode 13h top-left raster is the one inferred
#   link), so BMT maps it by the half turn Q = diag(1, -1, -1): the reader writes (X, -Y, -Z) in stored
#   corner order and every scene places a model by Q R Q (det +1). ⛔ Until 2026-10-06 the reader's
#   (X, -Y, Z) made every standalone mesh the game's MIRROR IMAGE and the scene carried one reflection per
#   placement to compensate; both are retired. The legacy assemblers took FALL.EXE's rules the same day:
#   Ry(-Y), and the RMB composition above, which keeps 9,982/9,982 retail exterior sub-block models
#   inside their block square where the old "mirror once after composing" kept 9,954.
# ⚑ Both block families route into the GUI 3D level pane and both are probed by CONTENT, not name:
#   an RDB states its object-root offset as EXACTLY 9,532 at +12; an RMB's sub-block sizes must tile
#   inside the payload AND its own name must read as text. 920/920 and 187/187, with zero claims on
#   the 187 RDI or FOO. ⚠ The name check is what carries the 113 RMBs declaring ZERO sub-blocks
#   (witch covens, carnivals, ruins) — real city blocks made only of loose scenery.
# ⚑⚑ EXTERIOR (RMB) BLOCK NAMES AND CITY LAYOUT ARE READ FROM FALL.EXE (RE-30 + an independent verifier, 2026-10-08;
#   docs/formats/daggerfall-fall-exe-rmb-names-20261008.md; `DaggerfallRmbBlockName`, `DaggerfallExteriorLayout`):
#   name = PREFIX[BI] + c5 + c6 + c7 + c8 + ".RMB" with BI/BN/BC = exterior data +49/+113/+177 per slot and a 45-row
#   prefix table (TEMP twice, rows 13 and 14); c5 = (BC & 0x10) ? exterior byte +46 : 'A'; c6 = "ALMS"[(BC >> 5) & 3];
#   temples c7 = 'A' + (BC & 0xF), c8 = BN's first digit; else "0" + BN below 10, else BN's first two digits. Looked up
#   by the FIRST 8 CHARACTERS, case-insensitive, first match: 45,425/45,425 retail slots in 15,251/15,251 locations.
#   Grid = record HEADER bytes 103 x 104 (⚠ NOT exterior +40/+41: the two width-0 taverns 36:61 and 37:270 load
#   nothing); slot = row * w + col, row 0 SOUTH, col 0 west; block origin (X + 4096 col, Z + 4096 (row + 1)), its
#   north-west corner, X/Z = header int32 +7/+15 as stored; sub-blocks at (X0 + slot.x, Z0 - slot.z); block (row, col)'s
#   64x64 automap goes to composed cell row h-1-row, automap row 0 north. ⛔ Verifier corrections: 263 RMBs are never
#   referenced (123 unproducible + 140 producible but unasked, not "123 never asked for"); w/h swapped scores 13,373
#   (not 11,780); the climate near miss reads column (X >> 15) + 1, raising the ext +46 agreement to 15,157; the debug
#   blockStr copy is an unbounded strcpy; the 47 h = 8 grids end one unit past their pixel. Explore > Maps opens every
#   exterior (location > Exterior; its detail opens with the location's name, so the Worlds search finds it): 2D the textured top view of the 3D scene (TEXTURED TOP VIEWS below) + composed automap + blocks + buildings, 3D one RMB block document per slot; a sibling Wilderness entry (location > Wilderness) draws the location's resident terrain block (the WILDERNESS TERRAIN block below).
#   ⚑ That 2D map's "Automap (game colors)" layer (`3ad7b93d`; hidden under the top view since 2026-10-28, O-1;
#   docs/formats/arena-daggerfall-automap-colors-20261014.md): FALL.EXE's 26-byte town automap table (1.07 0x17A103,
#   1.0 0x169FD7) through PAL.RAW, not ART_PAL.COL; codes 0, 250 and 251 undrawn, 117 the sky entry 3; only where the
#   game opens a town automap (record header byte 105 in {0,1,2,3,5,6,8}: 9,373 locations). It supersedes the
#   diagnostic hues (then a hidden checkbox), which stay the only, visible automap elsewhere; a block's Inspection keys
#   the colors.
#   ⚑ Its BUILDING MARKERS take the town automap's four color classes (2026-10-21, `DaggerfallExteriorLegend`): a building's
#   class is the one the town automap DRAWS at its sub-block's origin, the pixel under its marker (`OriginCode`: automap row
#   z / 64, column x / 64), else, on an undrawn code or an origin outside the block (1,805 + 25 retail), the table's class
#   of code type + 1 (shops and services 0xF0, guilds and temples 0x65, taverns 0xC7, houses and the palace 0x4D; a type
#   with neither is "other", which no retail block holds). PAL.RAW's entries only where the game opens a town automap (BMT's
#   hues elsewhere and without PAL.RAW, and the Inspection says why). ⛔ Not the former five OKLCH groups (palace its own,
#   taverns with guildhalls). Measured over the 920 RMBs: the marker shows the automap pixel's color at 7,175 of the 7,175
#   drawn origins (type + 1 alone 7,172: GEMSAL03's gem store and HAL's and KRAVAL00's temples sit on house code 19; palace
#   its own 7,150; taverns with guilds 6,885; the pixel read transposed 6,757); Daggerfall's markers 603 of 603.
#   ⚑ TEXTURED TOP VIEWS (2026-10-28, `69a7c34a2`, investigators + binding verifier;
#   docs/formats/daggerfall-top-views-20261028.md): an exterior's and a dungeon's 2D map opens on "Top view
#   (textures)" (DaggerfallExteriorTopView, DaggerfallDungeonTopView), WorldTopDown over the 3D view's OWN scene document
#   (DaggerfallExteriorSceneBuilder.Build / DaggerfallDungeonSceneBuilder.Build), its models read by SceneModelAsync, the
#   same gate-free read LoadModelAsync serves the 3D view (review DR-S9), one TopDownTileSource per layer registered by
#   DaggerfallWorldSource.RegisterTiles (the wilderness's route; G2: LoadMapAsync reads no model). Exterior: block keys read
#   WHOLE (ground, season, the north-row stamp in the key), scene.editor hidden, fronts only, flats skipped (billboards);
#   ladder = the default frame (grid padded 256), 64 px a ground tile down to 1. Pins (V-1/V-2): Daggerfall city 9,889 drawn
#   ground tiles and 6,495 holes (Wayrest, Sentinel the same), its north block row 95 (195 with the stamp ignored); holes
#   are transparent. The game automap and the hues stay layers, hidden (O-1). FALL.EXE's automap content sits 32 units
#   south-east of the geometry in three towns (not Sentinel): never move the overlay. Dungeon: ONE identity instance, fronts
#   only (with both sides a ceiling's back is the top on 97%+); 31% of the covered area hides a lower floor and floors sit on
#   a 256 lattice (94%), so the map offers "All" plus one slice per storey (TopDownSurfaceSet.Below: strictly below
#   256 (k + 1) - 0.5, straddlers clipped), one exclusive group, the start MARKER's storey visible (PH 6, TK 2, SB 7; no
#   marker: "All"); storeys from the drawn objects' heights (no mesh read); ladder padded 512. ⚠ A failed instance FAILS
#   the whole top-view layer (TopDownTileSource refuses the set; the CLI too). ⚠ The dungeon grid's orientation has NO
#   retail control (edge IoU 0.2473 rule vs 0.2458 z flipped): its test is synthetic. ⚠ Slices are a presentation choice:
#   FALL.EXE's dungeon automap (fog, AMF) is not read. CLI: classic map export <root> --world-entry <catalog id>
#   [--storey every|all|start|K] [--colors textures|automap|diagnostic] [--scale px a cell]: --scale a power of two
#   from 1 to 64 px a ground tile (128 for a dungeon), automatic the largest within 4,096 px; --colors automap or
#   diagnostic only for an exterior (automap only where the game opens one, and with PAL.RAW), written at their own
#   size (one pixel an automap pixel, 64 a block), so --scale and --storey refuse with them; --storey only for a
#   dungeon; --entry, --location, --weather or --thin-walls given with --world-entry refuse. The PNG is STAGED
#   (StagedStreamExport; Arena's top view through TopDownPngExport too): an existing file is replaced only by a
#   complete image, and a cancel or a failure leaves it (ClassicMapExportCommandTests:
#   TopView_CanceledBeforeRendering_PreservesDestination and
#   TopView_PublicationFailure_RemovesStageAndPreservesDestinationDirectory).
#   ⚠ G1 is OPEN: the four cases of DaggerfallWorldMapOpenBenchmarkTests.MapOpen_MeetsGateG1 (Daggerfall, Wayrest,
#   Arkbridge, Scourg Barrow) miss their latency or allocation bounds (`69a7c34a2`).
# ⚑⚑ RMB CONTENT IS READ FROM FALL.EXE (RE-31 + an independent verifier, 2026-10-08; docs/formats/daggerfall-fall-exe-rmb-content-20261008.md):
#   every RMB model turns by Rz(C) Rx(A) Ry(-B) of its record's +0x30/+0x34/+0x38 (& 0x7FF), a sub-block's yaw added to B; heights over
#   one flat ground H = 0 (FALL.EXE flattens a city's terrain; a wilderness entry stands each block on its plateau's level): block-level content at y, a sub-block's at y - 6 (FALL.EXE 1.0: y - 4).
#   Default state (marker option off, by day, entered in play): TEXTURE.199 = editor markers (markers row, never billboards); a block
#   flat with +0xE != 0 is a kind-8 person (sub_845f1) drawn like a misc flat with its own texture (B5; persons row; FLATS.CFG '?' hides
#   it only under DAGGER.GRD or a save-load build); archives 502-504/510 draw the climate's nature set, record & 0x3F.
#   ⚑ Dungeon (RDB) TEXTURE.199 flats are kind-0x22 MARKERS too (role by record & 0x1F; #10 Start exists only in the grid slot whose
#   entry carries the 0x400 start flag; serials = root u32 +31 plus counter A from 2, or B from 0xFA00 for #11/#18), and every model
#   plane draws sub_145CD's texture SET for its context (`DaggerfallTextureVariants`; rmb-content doc section 12). B5 + B12, 2026-10-09.
#   ⚠ Retail sub-block flats store BLOCK-ABSOLUTE positions, so the engine's composition puts 114 of 158 outside their block: placed as the
#   engine does and reported, never "fixed". Ground: record t & 0x3F, U/V jump tables at 2k + b0/b1 (k = t >> 6), texels 1..63 from the NW
#   corner; ground set by climate (+1 winter, +2 rain); ⚠ block document keys carry the climate: daggerfall/rmb/<climate>-<variant>/NAME.RMB (an exterior's variant is sub_88A68's at the default moment since 2026-10-27, O-W4 M1: winter for classes 1, 3 and 5, so 231-winter, 223-winter, 224-dry; a wilderness's objects-only reads .../objects/NAME.RMB).
#   ⚠⚠ NORTH-ROW STAMP (sub_88551 0x885E2..0x885FA, read; measured; seen in the Daggerfall city capture): when the far edge has
#   (Z0 & 0x7FFF) == 1 the stamp writes the ground AND scenery ONE TILE ROW SOUTH: RMB rows 0..14 on map rows 1..15, RMB row 15 DROPPED,
#   map row 0 left to the terrain; models, flats and heights do not move. Fires on exactly row 7 of the 47 eight-row locations (288 of
#   45,425 slots, all WALLAA00/01/04/08). Capture: shifted 95/95 tiles equal, unshifted 103/195, shifted north 36/195. A block does not
#   know its row: the exterior decides per slot (DaggerfallExteriorSceneBuilder.GroundShifted) and keys the document
#   daggerfall/rmb/<climate>-<variant>/ground-shifted/NAME.RMB; a layout cell carries GroundShifted.
classic dungeon info <ARENA2|dir> [-e NAME] [-l N]  # List MAPS.BSA dungeons, or one dungeon's
#   block grid (X, Z, resolved RDB name, start flag). -e is a SUBSTRING of the location name.
classic dungeon export <ARENA2|dir> -e NAME -o <dir>  # Assemble a WHOLE dungeon into one textured
#   GLB - every block of its grid, not one block at a time. Privateer's Hold: 5 blocks, 365/365
#   placements, 478 materials, extents 6,080 x 6,016 (a 3x3 block footprint).
# ⚑ BLOCK NAMES ARE MEASURED, NOT PORTED: a dungeon block's (BlockIndex, BlockNumber) resolves to
#   letter + 7 digits + ".RDB", letters "NWLSBM" indexed by BlockIndex. Derived by comparing the
#   number SET each index uses against the set each letter ships in BLOCKS.BSA over all 62 regions
#   - 4,232 dungeons, 40,263 references, ALL resolving, and all five sets IDENTICAL (not merely
#   same-sized). ⚑ The S family settles it: its three non-contiguous strays 204/205/999 appear on
#   both sides, which chance cannot reproduce. ⚠ Index 2 ('L') is UNUSED by retail and must stay in
#   the table - dropping it shifts S/B/M down one and mis-resolves three families at once.
# ⚠⚠ A block's Z GRID INDEX IS NEGATED in a BMT document, its X index is not. FALL.EXE ADDS both
#   natively (+2048 gx, +2048 gz; 0x366BF..0x3670B, RE-26) and BMT's frame conversion negates Z, so
#   compose the offset in the SAME frame as the block transform: added natively, negated after a
#   z-negating conversion. Mixing the two (adding +Z*2048 after the conversion) reflects the whole grid:
#   every block internally correct, the dungeon laid out backwards. (The legacy per-block transform
#   mirrored z to 2048-z itself until the 2026-10-06 chirality fix; it now places natively.)
#   ⚠ load_dungeon_block walks only object lists j*width + i for i, j in {0, 1} (0x35F4A..0x35FEE), so
#   the game never loads 78 of the 22,961 RDB models (lists 2, 6, 8 and 9 of 4x4 blocks); the cut-2
#   scene keeps them as native rows with a diagnostic and does not draw them by default (owner ruling
#   2026-10-06; possible cut content, listed on the game-daggerfall board); since 2026-10-14 (owner
#   ruling) they are also placed in the scenes' default-off scene.editor layer set as unloaded:k, which
#   the Daggerfall world adapter opens turned off (Layers shows them).
#   ⚑ rdb_parse_objects DELETES a model whose slot text's first 3 chars atoi to 703 or 704 when the block's
#   MAPS.BSA GRID entry is not (0, 0) (1.07 0x362EA..0x36338, 1.0 0x35781..0x357CF; sub_8DA4D; read + emulated
#   in both builds + verified, 2026-10-08, TestOutput/fall-exe-dungeon-70300-verify-20261008/REPORT.md). Only
#   "70300" qualifies: 144 records in 142 blocks, 7,214 placements deleted in 3,446 dungeons (loaded lists;
#   7,287 / 3,456 over every list). ⚠ The code reads the GRID bytes, not the start flag; retail cannot tell
#   them apart (every start block is at (0, 0)), so only the code and a synthetic test can. Same handling as
#   the 78: native row (`deleted` true) + `bmt.daggerfall.scene.grid-deleted-models`, not drawn by default
#   (deleted:k in scene.editor); a block read ALONE has no grid entry and draws it. Tower Kingsley is 13 blocks
#   (16 is its region): 3 deleted.
#   ⚑ DUNGEON FRAME CLEAR READ (classic-frame-clears-20261022.md section 2): FALL.EXE fills every pixel no span
#   covers with palette index 0xDF in buildings and dungeons (sub_50C23; sub_12A98B mode 0): PAL.RAW (3, 3, 3),
#   (12, 12, 12) promoted; ⛔ not ART_PAL.COL's (15, 15, 15). DaggerfallDungeonSceneBuilder.FrameClear reads the
#   install's PAL.RAW (retail's color without one). Exteriors: FALL.EXE's sky pass sub_3478D writes every byte of the
#   3D view before the scene (mode 2 fills nothing), so the sky IS the exterior clear: `DaggerfallSkyBackground` (the
#   next block).
#   ⚑⚑ EXTERIOR SKY READ + EMULATED (2026-10-26, investigator + binding verifier: a model equal to FALL.EXE on 3,000 of
#   3,000 states, 18 near misses each failing; docs/formats/daggerfall-fall-exe-exterior-sky-20261026.md): by day file
#   T[W[w] x 3 + C[class] x 15 + v], v = rand() % 3 after srand(day); time step f by minute (31 from 08:04 to 15:56);
#   h = trunc(180 (hi(16 Y C(p)) + hi(48000 (-S(p)))) / 3000) over the 2^28 sine table, Y 450 full / 140 reduced;
#   rows: image row max(0, 139 - h) + s for s < h + 75, else image A (213, 2); columns from (yaw - 705) & 2047, 511
#   shown per quarter, image B only in the sun's quarter (0 before noon, 2 from noon), q + 1 not wrapped; steep (h <=
#   -75) the haze byte 0; fog 0x77; night NITE + 300 stars, 0x0F below; 0xDF over the view when the band shows (h >
#   -75) and weather' > 1; a steep night view stays 0x0F. DAC 1..31 = the frame palette >> 2 (NIGHTSKY by night), 255
#   by time, the rest PAL.RAW, promoted. BMT (`DaggerfallSkyBackground` on every exterior and wilderness document): the steady state
#   at noon of day 363 (variant 0), clear weather (owner decision O1, 2026-10-26), the full view, screen-anchored at the
#   viewport (fx = 5 fy / 6, X(x) a FLOOR division, never C#'s `/`; the native frame at integer magnifications).
#   ⛔ Climate 223 indexed raw reads the desert's sky: FALL.EXE stores 228. Not drawn: moons, rain and snow overlays,
#   the dawn quirk. Known (V6, read), not implemented: DAC 1..31 and 255 are global, so FALL.EXE shows exterior
#   textures of those indices in the sky's colors (BMT draws them through ART_PAL.COL; which textures use them is
#   Open), and the town automap's code 117 in the sky's entry 3 (BMT keeps PAL.RAW's).
#   ⚑ Daggerfall TEXTURE SAMPLING: its XnGine models and its flats declare NEAREST samplers (`52285f1dc`;
#   XnGineModelTextures, where Battlespire's and Redguard's models keep automatic filtering, and DaggerfallSceneFlats),
#   and Explore > Maps opens a Daggerfall or Shadowkey source with the 3D view's distant filtering (display mipmaps)
#   OFF, every other classic world ON (`c990cb0a1`, Shadowkey since `d1500069b`: 6r51.app point-samples every surface,
#   0x1005116C / 0x10056288; ClassicWorldMapPane.PresenterOptions): the source's default applies when it opens or
#   reloads, before its first entry, and a manual choice holds across that source's entries (Daggerfall GUI-accepted
#   2026-10-27, TestOutput/daggerfall-filter-default-20261027/qualification.json; Shadowkey's GUI acceptance is open:
#   the commit leaves the interactive gates separate). ⚠ `render classic-world` does not read this pane option: it
#   point-samples only under --faithful.
#   Daggerfall SAVEn slots (`Core/Formats/Daggerfall/DaggerfallSaveSlot`, Bucket-B only — Steam ships
#     SAVE0..SAVE5 as autocloud stubs, so a slot is recognised by SAVETREE.DAT, never by the directory).
#     `SAVETREE.DAT` tiles EXACTLY: 19-B header (i32 version 0x126, i32 X/Y/Z, u16 index of the current
#     dungeon in its region's MAPDITEM table, u8 environment 1 outside / 2 building / 3 dungeon), an
#     i32-prefixed building block of 26-B records, then {i32 len; len bytes} records (len 0 = separator)
#     of a 71-B root + data, and a TRAILER the DFU reference never sees: u32 count, count x 39-B entries
#     keyed by record id, u32 0. ⚠⚠ DFU's "type 7 Light records are 39 x length" is a MISREADING of that
#     trailer (its first byte is a record id's low byte) and its break-on-overrun silently discards it.
#     ⚑ Root byte 35 == 0xFF marks the records that own a trailer entry — 23/23, as a two-way set equality.
#     Retail SAVE0: 64,836 B = 19 + 4 + 158 records + 2 separators + 4 + 23x39 + 4.
#   ⛔ A record id is (LocationId << 16) | serial, but the EXTERIOR LocationId is NOT among them: the
#     census is 0xC382 x125 / 0x0001 x17 / 0x0064 x11 / 0x02BC x3 / 0x5439 x1 / 0x5513 x1 = 158, and
#     0xC3810001 (the exterior) appears only in SAVEVARS +0x17AC. ⚠ One id is DUPLICATED (0xC382FA01).
#   ⚠⚠ The Character body's tail fields are at +0x1F9 (u32 51,250), +0x1FD (u32 game-time stamp ==
#     SAVEVARS gameTime) and +0x20D (gameTime - 1) — NOT +0x1F8/+0x1FC/+0x209, which read 13,120,000 /
#     134,155,008 / 0. Its +0x230 CAREER is a CLASS??.CFG image, byte-identical to CLASS12.CFG on retail
#     (runner-up 47/74 over 19 files).
#   ⛔ A Spell record's Index byte is a SPELL ID, NOT its position in SPELLS.STD and not "position + 1":
#     the six retail pairs are 10/9, 44/41, 7/6, 44/41, 29/27, 10/9 — "+1" holds on 3 of 6 — and STD id
#     58 is carried by two records. Find a spell by SEARCHING for a byte-identical 89-B record, never by
#     indexing. ⚠ Do not let the fixture mislead you: "Free Action" happens to be id 10 at position 9.
#   `SAVEVARS.DAT`: 62 x 80-B region blocks at 0x3DA, so the table ENDS AT 0x173A. ⛔⛔ 0x1738 is NOT a
#     free scalar — it is region 61's PriceAdjustment (0x3DA + 61x80 + 78), and a reader that also
#     surfaces it as "Unknown1738" is reading the same two bytes twice; we shipped that and published
#     886 as an open question. ⚑ The base is MEASURED, against the NEAR MISS: at 0x3DA the 62 price
#     adjustments are 757..1246 with region 17 = 813; at 0x3D2 (the base implied by an "end at 0x1732"
#     typo) all 62 price adjustments, legal reputations and persecuted-temple ids are 0. The only
#     genuine unknowns left are 0x1748 (8 B) and 0x1796 (525,007).
#     The file STATES its faction count (u32 @0x17CC = 366) and the 92-B records run to EOF; the reader
#     refuses a file where the stated count misses EOF (DFU derives it from the length instead).
#     ⚑ 366/366 resolve against ARENA2\FACTION.TXT — but only if you keep EVERY name an id declares and
#     TrimEnd BOTH sides. ⚑ Why: the 366 records span only 365 DISTINCT ids, because id 77 is stored
#     TWICE (slots 129 and 135), once per name FACTION.TXT declares for it ("The Guildmaster" and "The
#     Master of Initiates"). Measured over all three readings — all-names + TrimEnd: 0 mismatches;
#     first-name-wins: 1 (id 77); no trim: 1 (id 420, "The Dust Witches ", with a space the game never
#     trimmed). ⛔ "365 of 366, and the data is just like that" was published once and is WRONG.
#     gameTime is MINUTES @0x3C9 over 30-day months / 12-month years, minute 0 = 00:00 1 Morning Star
#     3E404; 524,043 = 22:03, 4 Morning Star 3E405 (`DaggerfallGameTime`).
#   `RUMOR.DAT` is a pure walk of {34-B header, textLength bytes} — the NUL terminator is INSIDE the
#     length and 0xFD is the line break. `BIO.DAT` is NUL-separated lines terminated by an EMPTY line
#     (the file's last byte is a NUL, so a naive split leaves two empties). `IMAGE.RAW` is 4,000 B =
#     80x50 8-bit indices through ARENA2\ART_PAL.COL (776 B: 8-byte header + 768 palette bytes, max
#     component 255, so FULL-RANGE 8-bit — promoting it as 6-bit VGA makes it four times too dark).
#     ⛔⛔ A HEADERLESS image's STRIDE cannot be settled by "the HUD strip is brighter than the view":
#     measured 76 -> 2.042, 78 -> 2.187, 79 -> 2.201, 80 -> 2.199, so the NEAR MISS SCORES HIGHER than
#     the truth and every stride from 76 up passes a 1.8 gate (only 40/50/64/72 -> 0.87/0.92/1.24/1.78
#     fail). ⚑ VERTICAL COHERENCE settles it, as it did for Redguard's WLD rows: the mean absolute
#     difference between vertically adjacent pixels has a UNIQUE minimum at 80 (11.600) over 60..120,
#     runners-up 81 (12.674) and 79 (12.697). ⛔ A per-column HUD-boundary standard deviation was tried
#     and PREFERS THE WRONG ANSWER (79 -> 12.62 vs 80 -> 13.98) — do not re-try it.
#     `AT<LocationId>.AMF` = u32 game-time + 10,240 B, equal to the type-0x33 DungeonAutomap record's
#     first 10,240 bytes except root bytes 39-41 and 67-69, which it zeroes.
classic level info <BS6.BSA|.BS6|dir> [-e NAME]  # Battlespire level census, or one level: its MESH
#   LIST (LFIL) plus the placements that index it (OBJD.IDFI + POSI/ANGS), lights, flats, bounds and
#   the authoring directory. Retail: 47 entries = 45 levels, 3,500 listed meshes, 7,428 placements
#   (7,426 resolving), 1,499 lights, 2,272 flats; ADR.TXT and the entry "C" are not levels.
classic level export <BS6.BSA|.BS6|dir> -e NAME -o <dir>  # Assemble one level into a single GLB,
#   each listed mesh placed at its POSI/ANGS (meshes resolve through 3D.BSA, 3D.BS6, then loose .3D).
#   POSI is in WORLD units (mesh native / 256), SECOND component vertical. ANGS is 2048-per-turn,
#   components = X/Y/Z, applied Y then X then Z, and GAME.EXE builds Rz(Z) Rx(X) Ry(-Y): Y NEGATED, X
#   and Z not (RE-27, 2026-10-06: sub_89004 0x89004; the ANGS words obj+1/+3/+5 sign-extended into it at
#   0x3D8B0..0x3D8F7; 7,426/7,426 placements emulated). ⛔ Recorded UNNEGATED until then: Ry(+Y) fails
#   exactly the 1,718 placements with Y % 1024 != 0, leaving 38 of 45 levels with no rigid map. Component
#   0 is the pitch that stands flat-authored geometry up (51% of flat-in-Y placements carry +/-90 deg,
#   72% of already-tall ones carry none); component 1 is the yaw (dominant on upright meshes 1,286 vs
#   657); component 2 the rare roll. ⛔ L8's 7volc ring fixes only the X SIGN (raw = 14/14 panels face
#   inward, negated = 8/14): all 14 panels carry ANGS (512, 0, 0), so it cannot see the Y sign, and
#   inward facing survives every isometry of the whole scene, so it cannot see chirality; the L8 extents
#   (18,432 x 5,410 x 16,898) are identical under both Y signs. The level exports as a proper image (the
#   half turn of `classic mesh export`); before 2026-10-06 it was the game's mirror image.
#   ⚑ FLATS ARE PLACED AND TEXTURED (2026-09-06): a drawn flat resolves its FILN sprite name through
#   BSI.BSA, which decodes. ⛔ They were recorded as blocked on the mesh-texture item; that was ASSUMED and
#   is refuted — a mesh carries an unnamed u16, a flat NAMES its sprite.
#   ⚠⚠ A raw regex scan for FILN over the file is WRONG (FILN occurs outside FLAT chunks too) and
#   reported a false 27/28 with a bogus `structs` miss; go through the PARSER.
#   ⚑⚑ MOST FLADS ARE MARKERS (GAME.EXE's BS6 loader, read + emulated + verified 2026-10-07; `Bs6FlatRules`):
#   FILN tests at 0x256A0..0x2596F (sub_870A9 = strnicmp, ASCII-folded, n chars: start 5, rstart 6, bstart 6,
#   restart 6, trigger 7, stuff 5, monster1 8, monster2 8, user 4, so `restarX` matches and `monster` does not)
#   make object type 0x22, which the dispatcher skips (0x3D780 -> 0x3D79F): 2,182 of the 2,272 retail FLADs.
#   Only 90 are drawn (the 15 character sprites' 28 + the 62 fires flmw00/flam00/flmw01; L8 17 of 112). Both
#   readers keep markers with their kind and never billboard them (`Bs6FlatAssembly.Markers`; S1 native row
#   `bmt.battlespire.bs6.markers`, for a viewer's map markers). ⛔ Until then all 2,272 drew.
#   ⚑ SIZE TRACED: a texel is s16 BHDR +22 / 256 world units on both axes (fild word at 0x8B747 off a verbatim
#   BHDR copy, the LAST BHDR binds, times the 1/256 double at 0xD9734 at 0x89DCA; ⛔ not 0xF5968): W*s by H*s.
#   256 on the fires, 66..125 on the characters. ⛔ The former STATED-ASSUMPTION 1 world unit per pixel drew the
#   characters 2 to 4 times too big. ⚠ SCAL is NOT the size: 0 on 2,262 of 2,272, and a FLAT adds a constant 0
#   (0x3DBBE; an object of type 9 adds 0.5, 0x3DB7A, no flat is one).
#   ⚠ GAME.EXE keys a FILN by its first 6 characters and loads the FIRST BSI.BSA match of `key*.BSI`, so monster1
#   loads MONSTER2.BSI (index 79, not 1,733): moot, both are markers, and every drawn FILN hits its own entry, so
#   the readers ask for FILN.BSI. BMT draws the default game state: with [0x16FFCE] set jaciel/faydra/deyanira
#   (and vatasha, in [0xDA43A] states 7/8) swap to CHILDJAC/CHILDFAY/CHILDDEY/VATCHILD.BSI and josian may hide;
#   recorded (S1 `stateNote`), not applied.
#   ⚑ CENTERED on POSI (RE-28 B1, 2026-10-07, read + emulated + verified: a FLAT is submitted with flags 1
#   at 0x3DBC0, which select the centered handler sub_8B840; retail: the fire sprites stand on the fire
#   pits, torches and fireplaces below them for 55 of 62 placements centered, 0 of 62 on their base).
#   ⛔ Built Y-DOWN on its BASE (y in [-h, 0]) until then. Double-sided; u runs along the camera's right,
#   v down, and no FLAT is ever mirrored (RE-28). The cut-2 `scene` reader declares the engine's
#   camera-plane billboard locked about +Y (all flats parallel, never aimed at the camera position).
#   ⚑ WORLD-VIEW WALK (B7a, 2026-10-10; docs/formats/battlespire-game-exe-walk-20261010.md section 6): the 3D view opens at
#   LoadMap's marker (the first 'start' FLAD unless a STRU record of kind 0x65 holding 0 or 666 names another, L5 -> its user
#   marker IDNB 635; `Bs6StartMarker`), the feet dropped onto the TOPMOST placed triangle from 64 above to 1,024 below it
#   (two-sided, above y 10,000, truncated toward zero; `BattlespireStartDrop`, over the floor plan's inspection read), the eye
#   72 above; `BattlespireWalkMotion` = GAME.EXE's motion and a WalkBody (eye 72, step 29, radius 16, 90 above the feet) at
#   unit scale 256, no document collision. ⚠ BMT truncates the EXACT height; GAME.EXE's float32 chop lands one unit toward zero
#   on 255 of 707 start-like FLADs (L2 56 vs the game's 55, L8 79 vs 80): pin BMT's own figures, the game's within one.
#   ⚑ FRAME CLEAR, SKY SHEET AND WATER READ (docs/formats/classic-frame-clears-20261022.md section 1;
#   docs/formats/battlespire-game-exe-sky-water-20261027.md): GAME.EXE fills every span no polygon covers with an x555
#   word (sub_6ee1c, sub_6f8a4): 0x3DEF (123, 123, 123) when the LEVELS.TXT line's haze is 444 (0x26385), else 0x0421
#   (8, 8, 8); under water 0x109A (33, 33, 214) with HAZE.666, far 1024, start 8 (sub_1109a: water level < eye y,
#   strictly); bit replication Assumed (<< 3 gives 120). The sky sheet (column 5 not 'x': lines 2, 3, 5, 6, 7) is a
#   world plane 400 (line 2) or 600 above the FEET (328 / 528 above the eye), drawn first in full rows over its clipped
#   quad (+-50 x far about the world origin), its texture anchored to the EYE: u = 0.25 (Qx + Qz) + o, v = 0.25 (Qz -
#   Qx) + o, o = the low 16 bits of bits(float32(-S/2 + s)) / 256, s = ((clock mod 100000) / d) mod trunc S, d = 150
#   after a load and 100 after the interface closes; HTBL row 31; hazed one level a row. The water (column 4 'Y', not
#   lines 1, 2, 7) lies at the main BS6's WATR (303 / 0 / 91 / 354 on lines 3 to 6), WATER2 frame (clock / 142) mod 8,
#   tints what lies FARTHER than the surface through WATER.001 (level texel / 2; R and G nearly cleared), then hazes it
#   at its own depth. ⛔ A zone is a DOOR STATE ([0x16C1AC], sub_4d153), not the inside of a zone object. BMT: lines 2
#   to 7 declare BattlespireEnvironmentBackground (per pixel at the view's resolution; the 20 Hz clock and the
#   interface-closed sky state Assumed; an element whose file is missing or malformed is declined with its reason, the
#   Inspection names it); every other line keeps BattlespireWorldSceneBuilder.FrameClear of the light's line (DMKK's
#   entry 444, its night line 555: owner to confirm; a level no line names 0x0421). The Inspection lists a level's door
#   zone records (Bs6ZoneRecord) and, for a sub-level, the reached levels' records that name it (INTOMB: L5's, not the
#   sub-level CATCOM's). Since `c5ccfcdfc` the world view hazes the geometry and lights it under water (the world-view
#   light paragraph under `sprite render`); not drawn: the water's tint of the geometry behind it, the zone state. ⚠ At
#   yaw 0 the center ray has u = v, so only a yawed pin sees a mirrored map
#   (BattlespireEnvironmentRetailTests).
#   ⚑⚑ MESH TEXTURES (GAME.EXE read + emulated + independently verified 2026-10-09; `BattlespireBsiLookup`,
#   `BattlespireTextureResolver`; TestOutput/game-exe-mesh-textures-re-20261009 and its -verify sibling): a plane's
#   DWORD at +2 (not a u16) is a base-40 BSI stem (`BattlespireTextureName`), and the stem takes the FIRST BSI.BSA
#   entry in DIRECTORY order whose upper-cased name starts with it and has ".BSI" after it (sub_73FC8 appends "*.BSI"
#   at 0x740A3; sub_2E199 walks the 18-byte records in order; sub_2E30C matches without backtracking).
#   ⛔ NOT STEM.BSI: the exact rule agrees with the game on 694 of 701 retail name keys. strut0 -> STRUT01, presto ->
#   PRESTO2, keyhol -> KEYHOLE3 and wwheel -> WWHEEL2 found nothing; an earlier longer name shadows gold -> GOLD00,
#   kepent -> KEPENT2 and post -> POST00. 693 keys resolve (686 exact, 7 prefix) to 691 entries; the 8 hand keys of
#   EPUNCH.3D match nothing (HAND.BSI is shorter) and draw SOLID 0xFFFE (0x73E0A), white. Solid keys (high word
#   0xFFFF, and 0xFFF0 in the hi-color mode retail runs) draw x555(low >> 1) with red high: the live fill writer
#   0x8C094, verified, so BMT's >> 1 and channel order were right. The model and scene documents ask their companion
#   source for the pattern itself (`ClassicModelCompanions` answers it); a prefix match and an unresolved stem raise
#   diagnostics and a `bsiLookup` material row. UVs (u0 absolute, deltas, /16), image and frame needed no change.
#   Battlespire SAVEn (install root, beside GAMEDATA): SAVETREE.DAT + SAVEVARS.DAT + SAVENAME.DAT +
#     IMAGE.RAW, ALL LITTLE-ENDIAN, read by `Core/Formats/Battlespire/BattlespireSave*`. SAVETREE is a
#     u32 0x00000100 then records back to back — u32 length (excluding itself), u8 type, a 65-byte
#     common header (u16 pitch/yaw/roll, f32 X/Y-up/Z, u16 flags, u32 FileID, u32 RecordID, u32
#     ParentID at +61), then a fixed body. 373,887 B = 557 records ending at 373,700 + a 187-byte
#     trailer. ⚠⚠ WALK BY THE LENGTH WORD, NEVER BY THE TYPE: the last record has type byte 0 and is
#     a 184-byte spell tombstone, so a type-sized walk desyncs there; the walk ends at the first ZERO
#     length word and the trailer (zeros but for 0x02 at rel 10/27/97/104/160) is UNDECODED.
#     ⚑ Positions are RAW BS6 units, NOT the /256 world units Bs6File callers use (-1122.0 vs POSI
#     -1122, 125/130). Object RecordID == OBJD.IDNB (130/131) and FileID == IDFI (130/130).
#   ⚠⚠ Header offsets are counted from the LENGTH WORD, not the type byte — measuring +37/+45 from
#     the type byte yields a different, meaningless population (300+ non-zero, max 0xFFFFFFFF).
#     Correctly read, +37 is non-zero on 8 of 557 (max 2,000,001,074) and +45 on 3 (max 8,707,024),
#     both overshooting the 1,169,900 clock, so NEITHER is a clock value. ⛔ 8,707,024 is +45's
#     maximum ALONE; it was quoted as the pair's for two rounds.
#   ⚠⚠ A Player body and a Monster body are NOT interchangeable at the tail: `+803` (SAVEVARID =
#     StaticEnemy ordinal + 1, 0 = none) is a MONSTER field — 97/97 monsters hold 0..56, the player
#     holds 0xED07ED00. `BattlespireSaveCharacter` takes a `BattlespireSaveCharacterKind`.
#   ⚠ ParentID does NOT all resolve, and "resolves to a record" is a WEAK test (Objects with IDNB 0
#     and 1 exist, so the sentinels resolve by accident). Taxonomy over 557: 1 = on the map 262,
#     another record 258, player 0xC350 9, 0 on THREE (Player, Options AND one Item), DANGLING 25 —
#     20 Monsters at 0x12715 (a DYNAMIC id no record carries) and 5 Items at BS6 ids. 532/557.
#   ⚠ Item names take THREE forms against UESP's ItemList, 275 + 31 + 17 = 323: equal outright,
#     the SINGULAR of a plural entry (Greave/Greaves, Gauntlet/Gauntlets, Pauldron/Pauldrons,
#     Boot/Boots — 31 records), or id 19 Clothes named by BSI sub-type. ⚑ ITEM ids resolve through
#     that list; `BattlespireItemTable` is the ENCHANTMENT oracle (TXT.BSA, 105/105 by id AND name).
#   ⚠⚠ SAVEVARS' 534-word region at 2,355 is NOT 534 log timestamps — the non-zero words are exactly
#     indices 0-4 (1,166,615 / 1,146,280 / 1,146,280 / 1,117,955 / 1,120,830) and a quartet at 16-19
#     (1,169,900 / 127 / 127 / 0x271000; 2,560,000 is PAST the clock). ⛔ The five are UNORDERED
#     (index 3 < index 4) — "descending, newest first" is refuted by its own numbers. The reader
#     takes the leading non-zero run BOUNDED AT 16 SLOTS: unbounded, the run reaches the quartet on
#     any save whose slots 5..15 are written, and this fixture's zeros there are the ONLY thing that
#     stops it — a guarantee that holds by data is not a guarantee. ⚠ The bound is a CHOICE, the
#     boundary is OPEN, and `LogTimestampWords` hands back all 534 raw.
#     ⚑ What discriminates the SAVEVARS block layout is NOT the tiling (fixed sizes tile for any
#     partition summing to 34,805) but each count word equalling its block's populated slots —
#     21/56/7/0/3/26, 6/6 — plus the ids resolving in the tree and the level BS6.
#   ⛔⚠⚠ SAVEVARS opens with the player body and bytes 0..790 match byte for byte, but that does NOT
#     settle UESP's 787 against 791: body bytes 743..790 are ZERO and SAVEVARS 791..1050 is a zero
#     gap, so any copy length in 743..1,051 is identical here. OPEN, not refuted.
#   ⚑ IMAGE.RAW is 80x50 LE u16 x555 (R bits 10-14) — the VESA 15-bit mode PATCH.TXT names. ⛔ Do NOT
#     reuse BsiFile's HICL expansion (>>11, >>6, >>1): pixel 0x10A4 reads (4,5,4) under x555 and
#     (2,2,18) under HICL; bit 0 is set on 1,804/4,000 pixels and bit 15 on none. RGB565 is refuted
#     by channel correlation (0.06/0.25 vs 0.88/0.89). ⚠⚠ Correlation is SYMMETRIC and cannot
#     separate RGB from BGR, and ⛔ the HUD strip CANNOT either — counted, rows 44..49 are B>R on
#     52/37/41/39/51/53 vs R>B on 6/23/22/27/16/12, and a BGR render makes the HUD BEZELS brass, so
#     "the HUD is brass" selects BGR. What settles it is the SCENE: ΣR 21,750 vs ΣB 14,522, R>B on
#     2,913 pixels vs 273, floor row 35 R>B 76/80 and B>R 0, and the brightest pixel (75,3) =
#     (31,31,14), a warm lamp BGR turns cyan over a floor it turns blue.
#   ⛔ Daggerfall Unity's SaveTree framing is REFUTED for Battlespire: this file's version word is
#     0x100 where DFU demands 0x126, and read DFU's way the first "record" at 0x13 has length 0, so
#     a length-driven walk dies on its own first record. Only the record ENVELOPE and most type
#     codes are shared XnGine lineage. ⚠ "and the next a length of 655,556,608" was an invented
#     illustration — that dword lives at offset 35 and follows from no step the framing takes.
classic map info <file> [-e <entry>]       # Map dimensions, levels, .INF refs, locks/triggers
classic map export <file> -o <dir>         # Arena: textured top view PNG (below); other formats: layers (--scale px/voxel)
classic map export <DF root> --world-entry <id> -o <dir>  # Daggerfall: an exterior's, wilderness's or dungeon's textured top view (TEXTURED TOP VIEWS above)
classic map export <PSP tree|ISO|CHD> --world-entry oblivion-psp/zone/<key> -o <dir>  # Oblivion PSP (`815afdca7`): the 2D map's default top view through the map's own surfaces (BuildTopViewAsync; a failed instance refuses), <entry id>_top.png (e.g. oblivion-psp_zone_shelf_top.png; characters outside A-Z a-z 0-9 _ - . as _), --scale an existing power-of-two level in px a world unit (automatic: the finest within 4,096 px); --colors stored = the stored-color world picture (no placed objects or markers, its own size, no --scale), <entry id>_stored.png; --storey and the Arena options refuse; both PNGs STAGED (OblivionPspTopViewCommandSupport, OblivionPspMapExportCommandTests)
classic map export <BoS install|disc image|level .DDF/.CLP> [-e <level>] -o <dir>  # Brotherhood of Steel (`ad9256013`): -e a level identity (bos/level/data/c1/bar), directory code or long name, ignoring case (a level file names its own); --colors textures (default)|lighting|height|automap|all writes <code>_top/_lighting/_height/_automap.png (the ladder level the map's tiles render, the height ramp's range printed; the automap at its 0.12 grid, north up); --scale = pixels per 16 world units, a power of two from the ladder's coarsest level to 64 (4 a unit), automatic within 4,096 pixels; REFUSED by name: a scale the ladder lacks (the range named), an existing output (before any is written), --colors diagnostic or stored, --location, --weather, --thin-walls off; each PNG STAGED (a canceled or failed picture leaves no partial PNG, earlier ones stay); any other input and a Daggerfall --world-entry refuse lighting, height and all (BosMapCommandSupport, BosMapExportCommandTests)
#   Arena .MIF (LZHUF layers) and .RMD (word-RLE wilderness chunks); -e reads from GLOBAL.BSA.
#   ⚑ Arena orientation READ from ACD/A.EXE (2026-10-07, v1.04/1.06/1.07): column = x>>7 runs EAST to WEST, row = z>>7 NORTH to SOUTH; heading 0 S / 0x80 W / 0x100 N / 0x180 E, clockwise; 3D view proper, so the ArenaYFlip GLB is not mirrored; the sun rises in compass-WEST. docs/formats/arena-orientation-20261007.md
#   ⚑ Arena FLATS READ from ACD.EXE (2026-10-09, investigator + verifier, TestOutput/arena-flats-re-20261009{,-verify}/REPORT.md, verifier binding): MAP1 (w>>12)==8 without bit 0x0200 = flat w & 0xFF; low bytes in ITEM[32..81] become entities (unset 0xFF slots match); FLOR low byte n = flat n-1 on a MAP1 block's top, n off a block; FLOR n itself in ITEM[32..95] is deleted (0000:47D7). Anchor = voxel centre, bottom edge at -base + Y; one texel = one unit, x4 F bit 2, x2 F bit 6 on .IMG only; camera-plane billboard; index 0 transparent; .DFA frame = (counter mod 256) mod n. ⛔ "snow deletes items 17-20, 29" is refuted. 9,353 drawn in the 271 INFO levels. BMT: ArenaFlatRules + ArenaSceneFlats (day, clear; frame 0).
#   ⚑ Arena CHASMS READ from ACD.EXE (2026-10-09, investigator + verifier, TestOutput/arena-chasm-re-20261009{,-verify}): the game draws NO water or lava surface. Each frame 0000:DEA8 copies one 320x100 frame of the LOOSE WATERANI.RCI/LAVAANI.RCI (5 raw frames) from the horizon row down as a screen-space background (water in every exterior, 0000:A483), the floor caster skips chasm cells, and a dry pit shows a flat PAL.COL 0x70 fill. *DRYCHASM/*WETCHASM/*LAVACHASM (the file on the NEXT line) texture ONLY the pit walls: the NON-chasm neighbours' faces into the pit (none between two chasm cells), +2 above to 98 below the floor whatever *CEILING, row 0 at the top, index 0 SKIPPED in interiors and the wilderness and DRAWN in cities (BA7F).
#   BMT (ArenaChasmSurfaces, a stated approximation): walls opaque down to the water line 100*R0/64-2, R0 = the first texel row holding ANY index 0 (WCAS/WATER family 27.6875, every lava texture 32.375, rivers 8.9375, PIT/SEAWALL 98) and 98 for dry pits and EVERY city chasm; one unlit quad there of rows 36..72 of frame 0, world-space, mirrored repeat (the 2D map averages the same rows); dry pits closed by an unlit 0x70 quad at -98. ⛔ OpenTESArena's -83 surface (its "guess-and-checked value") is gone: -25/-50/-10 (swimming) and -80 (dry) are ACD.EXE's EYE targets (FA06..FA5F), used only by the walk collision, which keeps a swimming eye 2 above the drawn water (a river's 8.9375 is above the game's -10 eye).
#   ⚑ Arena TEXTURES + PLATFORMS READ from ACD.EXE (2026-10-09, investigator + verifier, docs/formats/arena-texture-directions-20261009.md): every .INF chunk is stored TRANSPOSED (0000:B15B); image column 0 at a wall face's left edge seen from outside; an edge plate keys u on the dispatcher's row-pass face, so its N/W/E outward sides read MIRRORED as in the game (N inner side: BMT keeps the rows-south view, owner ruling 2026-10-14); a closed door is the voxel's FOUR wall faces (no plate); floors, ceilings and platform undersides lay rows WEST + columns SOUTH from the NE corner, caps (platform tops, block and MAP2 caps) rows west + columns NORTH from the SE corner; a platform side shows 4(t+1) rows ending at 64 - offset (8h / city 0,16,32,48,36,8,44,16 / wilderness (8h+4)&63), never scaled, the window unclamped; the underside is *BOXCAP two units above the bottom; MAP2 outdoors only, 99-unit storeys, low & 0x3F; texel 0 is see-through where BA7F != 0 (0x9 walls, edges, doors, platform sides: the assembly's keyed records 0x4000 + slot, a masked material). Platform words as loaded: wilderness (w x 192) >> 8, every *CEILING line's second number n >= 32 then (w x n) >> 8 in turn, in EVERY world (heights too; B7b), thickness word 24 + t in interiors AND cities, 40 + t in the wilderness. A solid word has its WHOLE low and high bytes equal (19 retail words differ from a 7-bit compare). ⛔ The OpenTESArena-derived rules drew floors turned 90 degrees, doors as a mid-voxel plate, banner text backwards on edges and city/wilderness platforms at the wrong size.
#   ⚑ Arena UNDEFINED ROOF CAPS (`d13db12b8`, owner ruling 2026-10-27; docs/formats/arena-texture-directions-20261009.md): *TOP 0 (91 of 93 retail .INFs; "*TOP 0" in the other two) makes ACD.EXE decrement texture id 0 to FFFF before its page division (B2EC) and its page selector reject the result without remapping (5C8A), so a cap draws whatever page was mapped last (seen as roof fragments of unrelated textures in a DOSBox run). BMT keeps the MAP1 wall and terminal MAP2 cap geometry and draws such a cap opaque, unlit SOLID BLACK (until then: the voxel's own wall texture), a stated presentation choice, never claimed as the game's surface; *BOXCAP platform tops and interior ceilings keep their own materials.
#   ⚑ Arena WALK + *CEILING READ from ACD.EXE (2026-10-10, B7b, investigator + verifier, TestOutput/arena-light-walk-re-20261010{,-verify}, verifier binding; docs/formats/arena-light-and-walk-20261010.md): *CEILING runs on EVERY line in file order (0000:EF7A): the LAST line's first number > 32 is the wall height D80C (else 100), its third number != 0 the fog-interior flag (FogInterior, was OutdoorDungeon), every second number >= 32 scales the platform words in turn and nothing undoes it, the ceiling texture is the one loaded after the LAST line. ⛔ BMT kept the first @FLOORS entry's directive: RD1.INF ends at 100 WITH its 282 scale (RANDOM1's 132 platforms move), RD2.INF at 100 not 120. The number reader 0000:F06B runs on into the next line after a one-number line. Walk (FB81/F697/F73B; masks 2026-10-13, TestOutput/arena-walk-masks-re-20261013{,-verify}, verifier binding, docs/formats/arena-walk-masks-20261013.md): each voxel stamps its mask into a 16 x 16 grid of 8-unit NATIVE cells shifted 11 (walls, 0x9 without bit 0x100, 0xA with it and blocking platforms Full, the 40/41-unit square; 0xD bands |cx-cz| <= 3 / |cx+cz-15| <= 3; collider flats (F bit 0, not an entity) the 40-cell diamond; doors passable, a stated choice: BMT has no click verb), below eye 60 FLOR instead (non-chasm Full, MAP1 ignored: a swimmer stays in its pool, swims under walls and climbs out facing an edge within [-16, +15] of 512), the stale target held per walker (E8BC, through Shared's walker state, `b3336942`; a fresh walker 0; a non-zero word with equal bytes gives 60 whatever bit 15, F9F0), the climb tested against the view heading and rising 6 a frame in place (F478's zero test holds a pure z climb in its clamp frame), then 6 frames of hover; no jump below 60, over an air chasm (the voxel the frame started in, [CB90]) or in the hover; a platform is walked under only when its bottom is ABOVE the eye, else blocked when top + 60 >= D80C or top + 60 - eye > 48; the wilderness (kind Wilderness) skips both, a step of 108; the step is instant. The start pose never opens in water (owner ruling 2026-10-14): IsOpen excludes chasms and a start point in a chasm opens at the nearest open voxel; ACD.EXE copies MHDR start point 0 untested (0000:E90B), no retail start is in one. Census = the verifier's C8 (945 interior / 389 wilderness platforms BMT's step 32 blocked). Motion is stated (ArenaWalkMotion: 364/s = 20 a frame at the INFERRED 18.2 Hz cap, gravity 1,300 fitted to the doubling fall, apex 30, no headroom). Lighting (octagonal distance, two row functions, LGT tables, fog interiors' floors at 320 / walls at 640): drawn since `c5ccfcdfc` (palette light Stage A; the Arena LIGHT line below).
#   ⚑⚑ Arena EXTERIOR SKY READ + EMULATED from ACD.EXE (2026-10-27, investigator + binding verifier, `f02aba4fe`; the design's rule equals ACD.EXE's own frame on 57 of 57 states, every pixel of rows 0..145, 21 near misses each failing; docs/formats/arena-acd-exe-exterior-sky-20261026.md; `ArenaSkyBackground`): every exterior frame 0000:D4B4 draws, before the floor and the scene, a WATERANI.RCI frame (D813 mod 5) on rows 73..145 (DEA8; CB5B = 1 at exterior entry, A4BA), the sky fill on rows 0..72 (table row 27 + y of DITHER.IMG before CCFE 0x200, DITHER2.IMG after, column x & 7), then in clear weather (BB09 0) the 40 stars (seed DGROUP:CB6E, drawn only where strip entry k + p is dark, p the index already under the anchor), the sun (0x100 <= CCFE < 0x300), moon 1 (top-left x >= 0), then the hook: the volcano (Morrowind; VOLCANO2 when max + min / 4 of the distances to (132, 52) is below 150, else VOLCANO3), the clouds (clear only) and 2..5 horizon images from the location's +0x34 seed (High Rock's is 0). DAC 1..8 = DAYTIME.COL (clear) or DREARY.COL entries k..k+7, k = (CCFE - 0x100) >> 1 by day, else 0. Fixed point over the 640-word sine table DGROUP:B03C (no formula reproduces it: read from the executable, `ArenaSkyTables`, offsets measured in all three builds). ⛔ MOON 2 IS NEVER DRAWN FROM ITS FRAME (E6CB decodes it to 0xCCAE, the pointer's address; all three builds). ⛔ VOLCANO3.IMG keeps its header flags (no OR 0x800, 292B:0278): transparent only because the retail file sets 0x800. Fog by day: rows 0..72 one index, 0x64. ⚠ The dawn, dusk and night remaps of the horizon images, clouds and water read the light table the game holds, [CCC2] (2294:032E): FOG.LGT's rows while fog holds, so BMT refuses fog outside full day (not emulated). BMT draws it on the scenes of generated cities and their wilderness windows (a window keeps its city's record): the steady state at 12:00 of the new game's first day (minute 346,320), clear (owner decision O1, 2026-10-27), still (water and VOLCANO2 frame 0), screen-anchored at the viewport (fy = Hi / 147 with Hi the image height, capped at 4,096; fx = 5 fy / 6; floor divisions; the 320 x 147 frame in 5 x 6 blocks at 1600 x 882), the band kept on the lens's horizon when pitched (S = round(M22 tan(pitch) Hi / 2)); a star whose dark test passes strip entry 263 is not drawn (BMT's rule; the game reads heap bytes there); map levels and chunks opened by file carry no location and get no sky, and interiors keep the viewer's clear (the Inspection's Background line says why). Not drawn: rain, snow, lightning, the thick-fog pass. The scene's lighting and its textures' DAC 1..8 and 0x71 are drawn by Shared's palette light programs since `c5ccfcdfc` (the next line), at the sky's own moment. A.EXE v1.06 and v1.04: the tables at their own offsets and the v1.07 rule (re-24's signatures, not emulated; the summary says so).
#   ⚑ Arena LIGHT drawn (`c5ccfcdfc`, palette light Stage A; docs/formats/arena-light-and-walk-20261010.md section 1, read and emulated): a source opened over a palette light registry (Explore > Maps, a capture: ClassicWorldSource.PaletteLights) reads each one-level document with a light request (ArenaSceneLightRequest; ArenaWorldSource.AttachPaletteLights) and ArenaSceneReading draws ACD.EXE's light by Shared palette light programs (ArenaScenePaletteLight): walls, doors, transparent walls, platform sides, MAP2 storeys, edge plates and diagonals by the wall function at their vertices (OctagonalStepRow, T C8E7, U C8E9, B BB02, Vertex, screen-linear), the inner side from an Int32 x 2 Vertex stream bmt.arena.inner-side (face code N 0 / W 1 / S 2 / E 3 and its plane in native units, -1 for plates and diagonals; SA-8: every assembly quad owns its four vertices, so the stream adds NO vertex); floors, the interior ceiling and platform undersides by the floor function per pixel (OctagonalRampRow I0 13, S 13, T C8E7); flats Instance at the node origin through DGROUP:CCC2 (the route reads the three original-camera members), F bit 3 raw; caps raw; BMT's water and lava quads one Constant row 3C87 >> 8 outdoors at night, dawn and dusk, else raw; the dry fill and the undefined roof caps (d13db12b8) keep their unlit 0x70 and black. Tables: rows 0..12 the LGT, 13..15 C3C6 (0x70, 0x64 in fog); the flats' 13 and 14 the level-load silhouette (16 zeros; an interior's Assumed: entered fresh, clear, by day) or the rebuilt one; PAL.COL with the moment's 0x71 and 1..8. Lights: the player's at the eye (320; fog 640 in the wall pass, a fog interior's floor pass 320), MAP1 0x80xx flats' S: (S << 8) and lit city lamps (0x380 for a stored 0x801D or 0x801E in a city exterior: 2294:02B4 swaps every 0x801E back at night), each shrunk to five eighths, within 2,048 of the eye (strict). States: an interior's own (14 / 13, BB02 8; a fog interior FOG.LGT, no level light); an exterior's from the sky it shows (ArenaPaletteLightEnvironment.Moment over ArenaSkyRenderer: one clock): clear full day RAW with the sky's black 0x71 and day blue 1..8 (so the default noon city draws as before but for those entries), fog by day FOG.LGT 640, night 14 / 13 lamps lit water row 10, dawn / dusk the ramp (n, C8E7 = n + max(n / 2 - 1, 0), C8E9 = max(C8E7 - 1, 0)); an exterior opened by file (no location) keeps the viewer's light, with the reason. The model is checked (ScenePaletteLightValidation.CheckDocument) before its environment is published; any failure (no LGT, no PAL.COL, a legacy copy over the texture or flat pixel budget, which charge each copy and its index image) reads again unlit (diagnostic and native row bmt.arena.palette-light, drawn false with the reason); the Inspection's Lighting line reads that row from the model returned. Approximations (native row bmt.arena.palette-light): walls interpolated in screen space (no column walk, no near-wall checkerboard), floors per pixel (the game's nine knots: 92.4% / 99.8%), level lights selected at the current eye (rebuild key Open), no Light effect or projectile light, pit walls the wall function over the floor pass (Open), undersides the floor function (Inferred), interiors keep PAL.COL's 1..8 and 0x71 (Open), lamps' sprites stay in the day state. Not drawn: the interior horizon band, the thick-fog pass, the ghosts' destination blend. Unattached readers (CLI, Assets, exports, the top view of an unattached source) are unchanged. Against a v1 capture receipt the gate entry arena-start refuses with category `lighting` until a new baseline is accepted. Not yet checked in the GUI.
#   ⚑ Arena RANDOM DUNGEONS READ from ACD.EXE (2026-10-12, investigator + verifier, verifier binding; docs/formats/arena-random-dungeons-20261012.md; `ArenaRandomDungeonGenerator`): named = CITYDATA locals 34..47 of provinces 0..7 (112), seed 1194:3B0C = NOT(ROL32(x | y << 16 with the province added to the LOW BYTE without carry, 5)) (⚠ the <digits>.MIF oracle cannot see the carry, only emulation does); wilderness = the door flat ITEM[15] (MAP1 0x8025, once each in WILD010/017/049), seed = the city record's +0x34 + ((((wy << 6) & 0xFFFF) + wx) & 0xFFFF), window (cx - (lx < 32), cy - (ly < 32)), -1 on the west/north edge (reachability open). RNG state *= 0x006D002D, next = state >> 16; N = 1 + next % 2 (4 for the active quest target), base = the state after that draw; stairs row first, redrawn until different, [p0, p1, p1, ..., pN]; level L reseeds base + L: tileset (next & 3) * 8, chunks ROW-major (next & 7) + tileset from RANDOM1.MIF, MAP1/FLOR verbatim, TARG + the chunk offset (a chunk past 64 adds none), TRIG/LOCK NOT offset (a game quirk), up 0x1D1D, down 0x1C1C except the last level, ring 0x7800, no MAP2, RD1.INF on every level, start south of the up stair (0000:2978). ⚠⚠ RANDOM1.MIF: the game opens the LOOSE file first (0000:6B26) and the GLOBAL.BSA copy is another revision (25 of 32 levels differ; it reproduces 8 of the 112 named dungeons); BMT reads loose, else GLOBAL.BSA, and records which. Quest chest 0x8000 | ITEM[7] (⛔ not ITEM[13]): a generator option, off. The monster spawner (1194:86F2) is not synthesized.
#   ⚑ Arena BUILDING NAMES + the IMPERIAL PALACE GATE READ from ACD.EXE (2026-10-12, investigator + verifier, verifier binding; docs/formats/arena-building-names-20261012.md): NAMECHNK.DAT (loose, 58 lists) through 1194:080B (race = the province byte, 8 Imperial; race 1 one word, race 2 "sen", races 8-16 lists 47-49); store templates expand %ef (seed (row << 16) | col, first word), %n (seed (col << 16) | row: the two seeds are SWAPPED) and %ct (lower case, as stored); wilderness taverns (r % 23, r % 23, inland) and temples (r % 3, r % 5) are named by the door's chunk cell, seed (gy << 16) | gx, never by the city. The Imperial City's palace doors (60,127)/(61,127) are a gate to IMPPAL.MIF at main-quest stage 8 only (0000:4192); ⛔ never key Imperial behavior on the location id byte (0, as North Point's). ⚠ v1.04's record builder has no id 0x02/0xE0 temple override (`ArenaGenerationBuild.ForcesFirstTemples`). Not modeled: the Riverbridge 59-byte %nt test, %en's stale coordinates.
#   ⚑ Arena WILDERNESS WINDOWS (2026-10-12, `ArenaWildernessWindowPlanner`): each city's wilderness entry lists, after window (31, 31) (the city's quarters only, no named door), the windows holding its 2 nearest taverns, 2 nearest temples and 4 nearest dungeon doors, window = (cx - (lx < 32), cy - (ly < 32)) of the pick, one entry per window labeled with every name it shows; key arena/city/p:l/wilderness/x,y, generated only when opened. Retail 1,886 windows (5..8 per city, none on an edge) and 1,059 dungeon entries. ⚠ A Shared map marker cannot open a document: a window's dungeon door names its dungeon, listed as a sibling entry. ⚠ Corners run -1..63 over the game's unbounded y * 64 + x: an edge window wraps to the neighboring row; one reading outside the grid is listed with no view.
#   Daggerfall WOODS.WLD (1000x500 heightmap -> greyscale PNG; 5x5 sub-grid per pixel read on
#   demand) and CLIMATE/POLITIC.PAK (1001x500 RLE overlays -> hue-per-value PNG).
#   ⚠⚠ A PAK's stored column c is map pixel column c - 1: FALL.EXE's climate and region lookups (sub_2010f 0x20125,
#   sub_20089 0x2009F) both pass the 1-based column (X >> 15) + 2 to the run walk sub_201b8, so map column x reads the
#   0-based stored column x + 1 and stored column 0 is never read for a location; POLITIC.PAK holds a location's own region
#   at column mapX + 1 on 15,248 of 15,251 (14,960 at mapX). ⛔ The edge columns cannot say which column is the extra one
#   (columns 0 to 2 are sea on every row; column 1,000 is land differing from 999 on 3 / 1 rows, as land columns do), so
#   "the first (or last) column repeats its neighbor" is no evidence either way. Since 2026-10-21 the world map places both
#   overlays at (-1, 0, 1001, 500) (`DaggerfallWorldFrame.OverlayBounds`; before, the political and climate borders drew
#   one pixel east of the places); WOODS.WLD stays at (0, 0).
#   ⚑ The world map's places take the TRAVEL MAP's dot colors and filter groups (2026-10-21, `DaggerfallTravelMapColors`;
#   FALL.EXE 1.07 tables 0x188774, a dot's FMAP_PAL.COL entry per type, and 0x188782, its filter bit; 1.0 0x1785E8):
#   FMAP_PAL.COL through the DAC (`DaggerfallTravelMapPalette`, the sprite section's FMAP_PAL.COL line), the legend in the
#   filter buttons' order (dungeons, homes, temples, towns), a group shown when the filter mask holds its bit: all four in
#   the mask's initial value 0x0F (the byte at 0x1788E3; only the buttons' click handler sub_9D8BD toggles it, nothing
#   resets it on open), so homes show as the game starts. The ships are BMT's own and hidden: their filter byte 0x32 at
#   0x188790 selects bit 18, which the byte-wide mask never holds. ⛔ Daggerfall Unity's indices differ on 7 of 14. Without
#   FMAP_PAL.COL, BMT's hues.
#   ⚑⚑ WILDERNESS TERRAIN READ + EMULATED (2026-10-27, two investigators + binding verifier: 38 CONFIRMED, 6 PARTIAL, 0
#   REFUTED, 6 added claims confirmed; a model equal to FALL.EXE byte for byte on 5 retail blocks, 18 walks, 5 flattens, 3
#   synthetic states; docs/formats/daggerfall-fall-exe-wilderness-20261027.md). FALL.EXE never reads WOODS.WLD's 1,000 x
#   500 byte map (= g[0] on 499,999): per map pixel its 47-byte record (u32 +0 seed, byte 8 THRESHOLD SET of the 0x400
#   block read where the offset table ends, u32[0] + 0x90 = 2,000,144: sub_C31AE's seek to u32[4] is refused by DOS,
#   Inferred, and retail's u32[4] is the same 2,000,144; sets (3,15,75,110) (3,20,90,110) (3,10,20,60); byte 9 >> 5
#   amplitude, >> 6 bias; 5 x 5 grid). Four 64 KiB maps (heights, scenery, tiles, wet) hold a 2 x 2 block BY PARITY, slot
#   (col & 1) + 2 (row & 1), 128 x 128 vertices of 256 units a pixel, addressed FLAT (edges read and write the next
#   quadrant, row or map; ⛔ a wrapping 64 KiB torus is refuted). Generator 0x153990: s = (s & 0xFFFF) x 797 mod 4,099 (⛔
#   not the C rand), reseeded per pixel, NEVER for scenery; draws r = next & mask halved while > limit. Build: grid + 0x80
#   at every 32nd vertex of a 129 x 129 grid, five-level midpoints (top, bottom, center = mean of the two diagonal means,
#   left, right; noise r & 7 halved while > amp, minus bias; later writes win), rows/cols 0..127 copied; tile = height
#   band with ONE dithered step down (⛔ water is NOT h <= 3: band-1 vertices dither into it, V-2; band 3 is rock, V-3);
#   class-0 vertices set their 3 x 3 (8-bit wrapped) to 3 after a stray write at origin + 4 x set; 4-neighbor despeckle;
#   slope rock (signed |dh| >= 2 of raw bytes, 0x80 skipped); no roads, no rivers (both entries are ret). Full reload
#   sub_C2FF5: the player's pixel FIRST, then its x partner, row partner, diagonal (V-4: the arrival pixel changes tiles,
#   scenery and coastal heights); then the autotiler (64d + 16s + 4b + r, 0xFE retries) and bit 7 on non-planar quads
#   (row/col 255 junk). Location pass sub_88732: a newly resident pixel found by binary search in the TRAVEL TARGET's
#   region MAPTABLE (the travel code loads it first, 0x87750..0x87766 / 0x1FF84, before the pass at 0x866D2: read by the
#   design review, WR-01 and WR-12, not independently verified; all 62 ascending; 148 block-mate searches on 71 arrivals
#   read one entry past the table, measured by the design review (WR-02), taken as no match, A12) is flattened to
#   floor(border mean) + 1 over 16(n - v) + 8 tiles (MAPTABLE nibbles). With the footprint's first row the tile boundary
#   (128 - ((Z_n & 0x7FFF) >> 8)) mod 128 of its north edge Z_n = Z + 4096 h, non-cities reach (2, 2, 6, 6) tiles W/N/E/S
#   beyond the footprint (14,841), cities are inset (6, 6, 2, 2) (310; 4 E or S on the 100 clamped), so 672,708 of
#   4,385,024 city footprint cells (15.3%) keep their generated heights; ⛔ the row (0x8000 - (Z_n & 0x7FFF)) >> 8 carries
#   the record's +1 and gives (2, 1, 6, 7) and 26.7%. Then the scenery pass (REGFLAT density clamped to 50, height window
#   of the LAST record read; the plateau gets scenery too). One ground set (100 digit + 2, +1 winter, +2 rain) and one
#   nature set (REGFLAT, +1 winter: months 0, 1, 11 for classes 1, 3, 5, or weather 5) for the block. On a travel the pass
#   uses the DEPARTURE's nature table, then sub_88A68, then the city stamp (sub_88551, RE-31), which REPLACES scenery (an
#   RMB 0xFF clears a sprite: Holham's 35 blocks write 4,359 tiles and 239 scenery bytes and clear 8,721; slot 0's sprites
#   6,320 -> 3,114; measured, package receipt p01). Every point FALL.EXE queries for a location's content (misc model and
#   flat positions, sub-block slots) lies on a WHOLE plateau quad, 1,272,720 of 1,272,720 (measured, package receipt p01;
#   not independently verified), so a block at the plateau's level is exact (A4). Height: the NW/SE triangle, Cramer
#   plane, -((y + 0x80) >> 8). BMT (`Core/Formats/Daggerfall/DaggerfallTerrain*`; `DaggerfallWorldSource` lists
#   `daggerfall/location/R/I/wilderness` after each location's exterior and dungeon, owner decision O-W3 S1): the arrival
#   state S0 (fresh process, fast travel from the same climate, the target region's table, after the stamp, before any
#   streaming) of the location's block at O1's moment with sub_88A68's sets (winter for classes 1, 3, 5: O-W4 M1, which
#   also moved the exteriors' block keys from -dry to -winter): 255 x 255 ground quads, 16 scenery chunks built direct (a
#   flat is one composition row; flats composed one placement each would charge about four and exceed 65,536), the town's
#   blocks objects only (daggerfall/rmb/<climate>-<variant>/objects/NAME.RMB) on the plateau (no plateau, no retail case:
#   each block at the terrain under its center, A13), FALL.EXE's sky as its exterior's, `DaggerfallTerrainCollision` (the
#   engine height) over scene.terrain; 2D = the top view of the 3D scene. Keys
#   daggerfall/wilderness/R/I/<col>,<row>/<climate>-<variant>/ground and .../scenery/k rebuild their level on a cache
#   miss. Bucket B: DaggerfallWildernessRetailTests (golden rows, footprints, quad census, Holham stamped, Daggerfall city
#   and Holham under the row budget), DaggerfallWildernessCaptureRetailTests (GPU). Not modeled: streaming while walking
#   (V-1), the 32 x 32 draw window and 512-sprite cap (everything resident drawn), ground shading (lit, flat normals),
#   land away from locations (O-W3).
#   Redguard maps\*.WLD (4 outdoor worlds, all exactly 263,432 B; RedguardWldFile, read off RG.EXE's scape
#   loader 2026-09-08): a 144-byte header (dword 7 = 263,416, the length before the trailer), the tile table,
#   a 1,024-byte level table, then FOUR tile records (22-byte header + four 16,384-byte quarters) assembled
#   into four 256 x 256 layers (0 height index + bit 7 split flag, 1 scatter, 2 surface record + quarter
#   turn, 3 unused) and the 16-byte "TULO" trailer. ⛔ The older "32-byte header + EIGHT 128 x 256 layers"
#   reading is SUPERSEDED (nine rows and 22 bytes off). Exported as <stem>_height.png, <stem>_surface.png
#   (<stem>_surface_index.png without the install) and, only when layer 1 holds anything (never on
#   retail), <stem>_scatter.png. ⚑ RG-F2 (2026-10-06, capstone + unicorn): every quad is drawn and walked
#   on its (cx, cz)-(cx+1, cz+1) diagonal (renderer FUN_003600E5, ground FUN_00351128: 28,680/28,680
#   emulated ISLAND samples); the loader ORs bit 7 into every nonplanar cell and never clears it
#   (0x34FD63), so the stored bit is NOT stale; each cell shows texels 1..63 of its 64 x 64 record; scatter
#   flats draw only when the tile header's u16 at +4 exceeds 1 (0 on all 16 retail tiles).
#   ⚑ Re-measured 2026-10-07 under this layout: the whole 144-byte header (the old note's 32 bytes plus 112
#   zeros), the level table, the four tile headers and the TULO trailer are byte-identical in all four files,
#   so the worlds differ only in their layers. ISLAND.WLD and EXTPALAC.WLD differ by exactly two bytes (four
#   files, three worlds), both in the SURFACE layer at diagonally adjacent cells (cellX 144, cellZ 135) and
#   (cellX 143, cellZ 136); ⛔ the old reading put them in "layer 7".
#   ⚑ Redguard scape SHADING READ from RG.EXE (B6, 2026-10-10, investigator + verifier): one SHADE row per polygon, world_ambient + floor(-(sun . n) b / 2^31) when facing world_sun (n unnormalized, world units), raw texel at row >= 63; keyed by the WORLD.INI world, not the WLD; the 32-bit product wraps for 107 + 107 border polygons (ISLAND w1, HIDEOUT w17), drawn unshaded; flats full-bright (600/600). World view only: each document its own model key. ⚑ Since `c5ccfcdfc` (palette light Stage A) a source opened over a palette light registry (Explore > Maps' pane registry, a capture's own: ClassicWorldSource.PaletteLights) draws the terrain by Shared palette light programs (RedguardScenePaletteLight): one material per TEXTURE record over its raw frame 0, each triangle's row in an Int32 Face stream (bmt.redguard.scape-row, the closed form), RawFrom 63, SHADE.nnn as the row table, then the world's HAZE.nnn (world_haze, absent 0) per pixel by view depth beyond 3,032 world units (pointer 0x3F00 - 21 (z - 3,032), row 0 at 3,800; engine frame Q / 256), the world palette as stored; the environment is published before the model returns. Approximate, stated: the pixel's own perspective-correct depth (RG.EXE: screen-linear within a span from a first pixel forced to 3,032; 1,205 of 1,425 realistic spans exact), the HAZE table read row-aligned (Assumed, O-R1, RE task RG-H1). Not hazed yet, a deviation from RG.EXE (whose post-pass hazes every span, Read): flats (their Instance post needs the uncorrected camera of a billboard), statics and objects (approximation; their light is a separate, untraced question, owner call O8). Not yet checked in the GUI. A reader with no publisher (RedguardWorldSource.Open alone, conversions, exports) keeps the unlit per-(record, row) variants and no haze; exports keep raw texels. ⚠ SHADE.nnn lives in 3dart: ClassicModelCompanions routes it R/3dart then R, and a miss falls back to raw texels SILENTLY (the first verification build drew it unshaded that way; RedguardWorldTerrainLightTests catches it). HAZE.nnn takes the same route since `c5ccfcdfc` (3dart first, then R; RedguardSceneCompanionResolutionTests). docs/formats/redguard-rg-exe-scape-shading-20261010.md
#   ⚑ Redguard WORLD-VIEW WALK (B6 + B13, 2026-10-10; `RedguardWalkMotion`): the eye is the camera TARGET, 116.6875 above the feet (Cyrus's origin 62 + SYSTEM.INI target_offset_y -14000 native), NOT the origin; Cyrus's 24-unit radius from 50 to 128 above the feet, unit scale 256 (the lens near plane follows it); NO full collision. A map with a terrain declares RG.EXE's terrain as its GROUND collision (`WorldSceneDocument.GroundCollision` = `RedguardTerrainCollision` over `scene.terrain`): Shared's presenter leaves the covered terrain out of its geometry collision and walks statics and objects as walls, the floor the higher of the terrain (at ANY height: RG.EXE's terrain is never a wall and its floor search has no upper bound) and a mesh within the 50-unit step (ISLAND: 130,050 covered terrain triangles). ⚠ Slides (51.18 to 80.67 degrees) are not modeled: the walk stands on terrain RG.EXE slides Cyrus down. ⚠ Turning the terrain set off under Layers hides its drawing, not its floor.
#   ⚑ Redguard SKY READ from RG.EXE (2026-10-15, adaptive rule 2026-10-19; investigators + binding verifiers; docs/formats/redguard-rg-exe-sky-20261015.md; core group landed 2026-10-19 in cycle 23, `1575f7f9d`; drawn in the 3D view since cycle 25 through Shared's screen background pass, canonical `64ec2106`): every frame RG.EXE paints its sky into the 3D view before the scene, the band of world_sky's 512 x 512 frame through HAZE.nnn (row 63 at the top, 0 at the foot) over the top half and world_background below; no world_sky or sky_disable 1 = MainLoop's clear (background 0, black). Inputs only through RG.EXE's own readers: SYSTEM.INI via 0x5D9FB ([3dfx] resolution=7 never wins), resolution 2 = 320 x 400, 3 = 640 x 480, 4 DECLINED (mode 0xD has no size, so no larger screen exists); sky_move and sky_disable tested == 1; necrosky.gxa remapped by 0x4C09FA (luma tables linear, 19661/38666/7209). BMT evaluates the native band ADAPTIVELY at the viewport (fy = Vh/H with H the 3D view at screen_scale, fx = fy 4Hs/(3Ws), the verdict's 64-bit floor-division form; images up to 4,096 a side): at the pixel grid it is RG.EXE's frame bit for bit (RedguardSkyRetailTests: 16 emulated golden frames). Drawn in the 3D view by RedguardSkyBackground on WorldSceneDocument.ScreenBackground (Shared's pass also stretches a capped image over a larger viewport); the Inspection "Sky" line names its inputs. `render classic-world` captures draw it too (ClassicWorldNativeCapture applies the document's screen background at the source's first frame, the frame the FIRST sky world a presenter shows opens on (unless the pane showed a Brotherhood of Steel level before any Redguard world: its clear seeds the counter at 0, bos-level-worlds.md 17.4): every retail sky drifts (sky_move=1) and the presenter's counter is never reset, so a later world in the same Maps pane presents at the running count, which the receipt's appearance.screenBackground states with the sky's description; 2026-10-20; ⚠ until then the headless capture ignored it, so cycle 25's capture gate matched a sky-less Redguard START exactly: capture = live renderer needs the sky in both). ⚠ The drift's 12 frames a second are Assumed; camera glide is not modeled; [V2] item 9 (a) met: RG.EXE's own index digests of every synthetic state in all three modes and of 376 retail and golden states (Resources/Redguard/rg-sky-golden-v1.tsv), emulated in TestOutput/redguard-sky-digests-20261019.
#   ⚑⚑ Redguard .3DC READ from RG.EXE (2026-10-28, `f14e01917`; investigator + binding verifier + design review;
#     docs/formats/redguard-rg-exe-3dc-20261028.md): a .3DC is RG.EXE's own compiled multi-frame .3D (written under
#     option 0x10, read back verbatim through header +0x2C bit 0). Preamble word +0xC bit 0 = narrow (3-dword records),
#     else wide (4); a file whose record width contradicts it is refused (none in retail: 0x2011 on 110 narrow files,
#     0x4012 on 37 wide); narrow frame f = key (word +0xE) + (int16 << byte +0x17), never accumulated (0x365D35; K = S =
#     0 on all 110 narrow files); narrow normals 10-bit fields (x bits 20..29; NOT unit length: a still lights with them
#     rescaled to 256), plane data 6 int16 << 16. ⛔ A .3DC plane's corner-1 and corner-2 UV slots are NOT UVs: 0x348CB0
#     overwrites them with P0.N and a plane-data pointer; corner 0 is the stored dword << 4 (read back >> 4,
#     arithmetic). The UVs live in each frame's plane data: the u/v gradients 0x348363 builds from THAT frame's points
#     and ONE shared corner-1/2 word pair per plane, which BMT recovers by inverting the builder (Redguard3DcUvWords:
#     window 1 on six sampled frames, then window 8 on every frame, Python round(n / d) rounding, a 2^24-estimate
#     budget, cached per file content, 512 files; retail narrow 2,750,904 of 2,750,945 valid plane-frames exact, wide
#     1,014,381 of 1,014,381; combined word digest fb6edf1e...) and feeds the .3D UV rule, so every .3DC draws textured;
#     the keyframe reading (84,136 narrow / 18,314 wide plane-frames) and the stale slots are ⛔ near misses. The fourth
#     record dword is stale (never read); the former "unaccounted region" is the face query's cell index (header
#     +0x1C/+0x20; 146 files, 114,016 entries on plane starts). ⚑ Actors: no animated object's MPOB row names a mesh
#     (656 of 656), so before `f14e01917` no actor was drawn; an actor row (RedguardRgmAnimations; labels matched
#     ordinal and exact, BMT's rule) now draws a still of its rest frame = RAGR group 0 (the record whose id is 0) and
#     its first kind-0 entry, kind-3 entries consumed, through RAAN's flat frame table (0x9225D, 0x1A0D7, 0x1A434; 192
#     of 212 actors are not on (entry 0, frame 0); CYRUS cyrsa004 f1, GREMLIN grema001 f92), the mesh through the map's
#     ROB (placeholder -> loose .3DC, one parse per file per scene; an inline segment at frame 0 only), at the row's
#     transform; scripts not run (every row drawn; 30 CATACOMB rats have no group and are not drawn); ISLAND 2,950
#     placements, START 27. A table that does not read (or repeats a label) draws the map without actors
#     (bmt.redguard.rgm.animations-unread). Since `d3dcb424c` the world scene places one instance per drawable static,
#     object (actors included) and flat row, keyed <map model key>#part/<row>, one shared document per model
#     (RedguardWorldParts; the terrain is GeometryElement, and the bare map key still composes the whole map), so a 3D
#     click inspects that row as its 2D marker describes it (Object, Source "MPOB row n, type t", Rest frame "<stem>
#     frame f of N (RAGR group 0's first frame entry)"). The legacy level path's texture resolver reads TEXTURE.215,
#     .217 and .436 as Redguard's (DaggerfallTextureFile.Parse with BethesdaGame.Redguard: the by-name refusal is
#     Daggerfall's alone; RedguardTextureResolverTests). The walk eye stays SYSTEM.INI's target (set A; set B only for
#     player attribute 0x69 == 1, the attribute camera is the showObj*/lookObj script cameras'). A mesh outside any map
#     uses 3dart\REDGUARD.COL, RG.EXE's startup palette (= island.col; a stated choice on a Read fact), not world 0's
#     sunset.col. Assets and `classic mesh export` show frame 0 and `mesh convert` writes frame 0 with the later frames
#     as morph targets and a pose clip (owner call 7.3); actors do not animate in the world (a Shared world-scene clock
#     is requested). Stated: the actor origin is the MPOB position (some placed objects hang visibly above the ground in
#     the inspected START capture, so placement accuracy is not claimed); per-vertex UVs stand in for the unverified
#     rasterizer (C3c), an n-gon's corners 3 and up keep their frame-0 fit in the morphing document. Checked in the GUI
#     on START (opened, 3D/2D retention, a character's selection outline, and a click naming SBRENNAN, MPOB row 17, type
#     257, with its rest frame). Open: the full-map comparison against the independent collection, the original
#     rasterizer, world animation.
#   Explore > Maps' Arena 2D map paints the textured TOP VIEW of the scene document (A3, `574d24793`, 2026-10-19), the
#   picture the CLI writes (A1 below), as a lazily streamed tile layer (`arena.top`): ArenaWorldSource.LoadMapAsync reads
#   NO model and builds no raster, it attaches a TopDownTileSource over the level's ladder; Shared's map streamer (S0b)
#   requests tiles only while the 2D view shows the map, the first tile builds the level's surface sets once from the
#   cached Preview model (one model and the last two surface sets retained by document id) and each tile renders
#   TopDownRasterizer into a RegionalMapRasterTileSource; a 3D-first open (Open in Map Viewer) builds nothing. Measured in
#   cycle 21 (the two explicit five-entry benchmarks, install directory and CD image, bench-citydata): gate G2's added
#   3D-first time -4 to +25 ms against 150, gate G1's added 2D time 89 to 453 ms against 1,000, every memory bound met.
#   ⛔ Gone with A3: the 2026-10-09 texture-average rasters (`ArenaMapTextureColors`, the mean opaque texel color of the
#   voxel's texture) and A2's placed whole-level raster (HELD 2026-10-15 at +363 / +199 / +168 ms 3D-first); the 10-15
#   lazy A2 variant is superseded in whole (TestOutput/textured-maps-a2-lazy-r2-20261019/FACTS.md). Thin walls and wall
#   outlines are vector shapes (S0c).
#   ⚑ Above it, a hidden "Automap (game colors)" layer (`arena.automap`, no exclusive group; `3ad7b93d`;
#   docs/formats/arena-daggerfall-automap-colors-20261014.md) draws ACD.EXE's own automap: readers 0000:303C
#   (interiors, cities) and 0000:3161 (wilderness, no fog) over MAP1, FLOR and the .INF's 1-based ids (slot + 1;
#   wall id map1 & 0x3F: LEVELDOWN 0x97, LEVELUP 0x95, MENU 0x4A, else gray), through AUTOMAP.IMG's own palette
#   (never PAL.COL), every cell seen at full intensity (0x15), empty cells transparent; `classic map export --colors
#   automap` writes it at the game's 3 px a voxel. ArenaLevelMarkers matches walls by the same ids (18 more
#   BLANK.MIF menu walls than the old high-byte rule).
#   CLI (A1, `d211e1f7`): `classic map export` paints the TOP VIEW of the scene document the
#   3D view draws (Core/Rendering/TopDown: the up-facing front of every surface, highest wins, MAP1/MAP2 tops over FLOR
#   on a tie), <stem>[_Lnn]_top.png at any --scale (a power of two from 1 to 128 px a voxel; automatic: up to 64 within
#   4,096 px). Floors (col, row) = (py, 63 - px) and caps (63 - py, 63 - px); 64 px a voxel is texel-exact for every
#   voxel texture, the world-mapped water/lava (one texel a native unit) only at 128, and below it the report says how
#   many texels a pixel averages; dry pits PAL.COL 0x70; passages under non-fog interior walls shown; doors, see-through
#   walls, edges and diagonals stroked unless --thin-walls off; --colors diagnostic or no install = the old hue planes.
#   Bucket-B pins (`00732d61`): every ladder level's SHA-256 against V1, a Python reference written from the RE docs
#   and the formats alone.
#   Fallout .MAP (72 in FO1's MASTER.DAT at version 19, 155 in FO2's at version 20 — the layout is
#     otherwise IDENTICAL between the games; BIG-endian): `classic map info` prints the header
#     and a per-elevation tile census; `classic map export` writes <stem>_elevN_{floor,roof}.png.
#     ⚠ The CLI export's colours are DIAGNOSTIC (hue per tile id, ids 0-1 = empty = black), NOT the
#     game's art; a floor authored as two alternating variants reads as a checkerboard there. ⚑ The GUI
#     (FalloutMapLevel2DSource, the Fallout world adapter in Explore > Maps) draws the GAME'S OWN ART on
#     the lattice read off FALLOUTW.EXE (square_coord FUN_0049e8b4: floor tile x increases to the LEFT,
#     y right and down; tile_coord/obj_bound for hexes and sprites); the retail control (walls and
#     scenery over empty floor: FO1 127 of 77,195 under this frame vs 962/569/1,548/1,199 mirrored or
#     transposed) fixes the hex-to-square relation, NOT the handedness of the whole picture.
#     Layout (FalloutMapFile's own doc is authoritative; read off map_load_file FUN_0047471c, verified by
#     EXACT TILING on 72/72 and 155/155): a 236-byte header (60 named + 44 UNUSED DWORDS), then the
#     GLOBAL and LOCAL int32 variables, so the first grid starts at 236 + 4 * (globals + locals); ⛔ NOT
#     at 236 (the old reader was off by whole cells on every map with variables). ⚠⚠ Those unused
#     dwords are ZEROS and zero passes a "valid tile id" range test, so scanning for the first
#     plausible grid is wrong. Then 100x100 cells per present elevation, two u16 each (roof, floor),
#     40,000 B apiece. ⚑ Elevation flags @+40: a SET bit means the elevation is
#     ABSENT, and the CLEAR bits say WHICH elevations the consecutive grids are — FO2 ships 2 maps
#     with flags 0x2, where elevation 0 is missing and the first stored grid is elevation 1, so
#     numbering grids by position mislabels them (FO1 uses only 0x0=3, 0x8=2, 0xC=1, which all
#     start at elevation 0, so the bug is invisible there). The header name
#     @+4 equals the file name on 72/72 — read it to its NUL TERMINATOR, not by trimming trailing
#     NULs: CAVES.MAP has authoring leftovers after the terminator and a trim yields "CAVES.MAP AP".
#     ⚠⚠ A fixed-width string field is NUL-PADDED or NUL-TERMINATED and you must measure WHICH —
#     the two want opposite code and both fail invisibly on a console. Redguard's MAIN.SFX banner is
#     the padded case (TrimEnd() does NOT strip NULs, so it needs TrimEnd('\0')); this is the
#     terminated case, where TrimEnd('\0') is exactly wrong. Both bugs were found on 2026-09-06.
#     ⚑ A tile word's LOW 12 BITS index ART\TILES\TILES.LST 0-BASED (the renderer builds the art id
#     from tile & 0xFFF, never through a prototype; ⛔ NOT PROTO\TILES\TILES.LST 1-based, which draws a
#     third of the floors with the wrong tile); bit 12 is a flag (cleared on roofs by the loader, a
#     floor cell carrying it is skipped). ⛔ The old "LAGUNRUN has 257 stray roof words" was that flag:
#     2,120,150 of 2,120,150 non-empty words resolve to a shipped FRM. The five script lists and the
#     OBJECT section (three per-elevation counts, present or not; FalloutMapObject) ARE decoded.
#   Daggerfall SKYnn.DAT (32 sets; per time step f 0..31: palette f at 776 f, a 64 x 256 haze table at 0x6100 +
#   0x4000 f (⛔ NOT padding), image A at 0x86100 + 0x1B800 f, image B at 0x3F6100 + 0x1B800 f) render via
#   `sprite render`; ⛔ its w/e (west/east) labels are Daggerfall Unity's: FALL.EXE draws B in the sun's quarter and
#   A in the other three, and takes only entries 1 to 31 of palette f, each >> 2 (the sprite route still draws the
#   whole palette, O12). SKYPAL.DAT beside them is a palette pair, not a sky set.
# ⚑ A J2ME title IS its JAR: `stats <file>.jar` works on Stormhold/Dawnstar/Oblivion mobile because
#   ClassicGameLocator matches the install markers against the archive's ENTRY NAMES, and the
#   analyzer mounts a file source as an archive and a directory through the profile — so a JAR and
#   the directory it was unpacked into behave identically. Shadowkey's root is the Symbian
#   application directory (…\system\apps\6R51); an Oblivion PSP root is one extracted UMD tree,
#   or the UMD image itself since 2026-10-15 (the GR.ARC note above).
#   Travels record synthesis (measured 2026-09-05): Stormhold 440 (S* — classes, races, skills,
#   items, spells, monsters, sprite families, drops, dungeons, NPC strings), Dawnstar 482 (D*, the
#   SAME table readers over its .lmp lumps plus helptext), Oblivion mobile 616 (OMAP levels, OATL
#   atlases, OMSC scripts, OMTX lang strings), Shadowkey 9,365 (SZON zones, SENT placements, STRG
#   triggers, SSUR surfaces, SMSH meshes, SSPR sprites) and Oblivion PSP 87 (OPAK pack entries,
#   keyed by a NAME hash so a cross-build diff over the seven dated betas compares like with like).
# ⚑ Shadowkey TEXTURES READ from 6R51.APP (investigator + verifier pairs 2026-10-12; docs/formats/shadowkey-6r51-texture-sampling-20261012.md):
#   a mesh skin is drawn ONE WORD LATER than stored (record word T + 4 + s*w*h + n, T = the texture count word; the
#   last skin's last texel shows the sequence-count word): never "fix" the shift back. A displayed 0x0F0F (all 16
#   bits) is a CUTOUT (no color, no depth) on all 10 mesh rasterizers; ⛔ zone .ztx textures are NOT keyed (palette
#   index 6 draws magenta although the .zlu maps it to 0x0F0F); sprites key the palette ENTRY 0x0F0F, not an index.
#   A .zsk sky shows a fixed 256 x 256 window at word T + 4 whatever its header says (counted: stored n + 1;
#   uncounted: n + 2), unkeyed and unlit. ⚠ Retail's all-zero interior skies cannot tell the uncounted two-word
#   shift from one word; only a synthetic sky can.
#   ⚑ FRAME CLEAR READ (classic-frame-clears-20261022.md section 3): 6r51.app draws the .zsk sky INSTEAD of
#   clearing; its no-sky clear is this[0x630] = 0, shown through .zlu entry 0 = 0 (21 of 21 zones): black.
#   ShadowkeyWorldSceneBuilder.FrameClear is black for every zone; where an interior's sky cap does not reach, the
#   game keeps the previous frame, which BMT draws black (stated approximation).
# ⚑⚑ Shadowkey ZONE TEXTURES READ from 6R51.APP (investigator + binding verifier 2026-10-26, design review applied;
#   docs/formats/shadowkey-6r51-zone-textures-20261026.md): per INTERIOR cell (the caster never lists a border cell)
#   floor = .zcp byte 32, ceiling underside 30, ceiling top 31 (open and blocked cells); walls are STEPS painted with
#   the NEIGHBOR's band slot (east N26 riser / N22 downstand, west 27/23, +row 28/24, -row 29/25; riser when N's floor
#   is higher at either shared corner, downstand when max(C floor, N ceiling) < C ceiling; raw heights, no full walls;
#   x edges skip both faces when N byte 22/23 = 0xFF). ⛔ C's own slots, swapped bands and band slots for floors are the
#   near misses (44,856 / 58,662 / 472,570 faces move). UVs generated: u = (a + offU) << s0, v = (b + offV) << s1,
#   (a, b) = (X, R) floors and ceilings, (+-R, H) x walls, (+-X, H) row walls; .sur flag 0x02 negates u (and swaps
#   x-wall modes), 0x01 v, 0x20 hides; byte 7 signed (0x80..0xFF draw texture 0); vertex u, v >> 7 (half texel). Byte
#   35 nudges grid corner (i, j) half a tile (codes 1..8; UVs follow, the light does not). Triangles (v0,v1,v2),(v0,v2,v3).
#   ⚠⚠ The .zmp cell u16 at +2 is the 8.8 CORNER LIGHT (calc_lights reproduces 331,776/331,776); vertex L = corner light
#   - view depth / 2 (+ player light, flicker), clamped [0x400, 0x3F00]; the .zlu row is (L >> 8) + k, k = (flags >> 4)
#   & 3 adds ROWS (the bank pointers are row offsets). ⚠⚠ NOT per-pixel Gouraud: a scanline span whose end lights differ
#   by at most 0x800 draws at ONE row, (La + Lb) >> 9 (84.9% of triangles at zero view distance), and only steeper spans
#   step per pixel, screen-affine (read by the design review in the verifier's listing, not emulated). The game never
#   opens a .pal. Zone camera proper: (X, row, height) +Z-up right-handed is unmirrored (the placement mirror is read:
#   see PLACED MESHES AND SKY below).
#   BMT: the static union, single-sided; roofs and sky lids ON in layer sets shadowkey.zone.roofs / .sky-lids (747 / 798
#   sit below the game's eye, camera +0x224 = feet + 650, read 2026-10-28; 1,151 / 1,083 at BMT's former 819-unit eye;
#   the roofs-on default is up for an owner recheck at 650, not yet decided); only zero-area triangles dropped, edge-on
#   slivers kept (⛔ an axis test dropped 1,285 visible ones), inverted ones dropped unless flag 0x08 walls / 0x04
#   floors; light: the world view (a source opened over a palette light registry: Explore > Maps, the classic capture)
#   draws 6r51.app's VERTEX LIGHT by Shared palette light program since `c5ccfcdfc` (ShadowkeyZonePaletteLight): base
#   W+0x484 (scalar 0, Inferred) + the STORED cell light (Int32 Vertex stream bmt.shadowkey.zone.cell-light, the .zmp
#   u16 clamped [0, 0x3F00]; ⛔ not CornerLight's [0x400, 0x3F00], CL-S6), ViewDepthLinear (- floor(z) / 2) and
#   ChebyshevGridBonus (+12/+8/+4 levels at distance 0/1/2 from the camera's cell to the PASSED cell, an Int32 x 2
#   Vertex stream bmt.shadowkey.zone.passed-cell: Stage A admits only Vertex inputs before the clamp, and the terrain
#   shares no vertex, so it costs no vertex; camera +0x228 in its default state, Assumed), ONE clamp [0x400, 0x3F00]
#   after every term, row (L >> 8) + k (k a Face stream over the stated face list), the .zlu as ColorCodes Rgb444, the
#   .zfg post per pixel min(15, (floor(z) x 5,461) >> 20) (W+0x5C8 = 0x10000 / 12 as an integer, Inferred: level 15 from
#   2,881 mesh units, not 2,880), RGB444 x 17 (Assumed); one primitive lit/ztxNN and one material <stem>.ztxNN light per
#   texture over a copy of its .pal PNG, no variant image; the document is checked (CheckDocument) before its
#   environment is published, else read again with the variants (native row paletteLight drawn false with the reasons).
#   Exact at the vertices under those two assumptions; rows inside a triangle interpolated per pixel (the game: one row
#   per shallow span, read, not emulated); not drawn: the texel mask (C7), the far spans (C6), flicker, full-bright,
#   quarter light, the scroll. The October 26 stand-in (one row per triangle at its centroid, zero view distance, no
#   fog) stays a Constant program one switch away (ShadowkeyPaletteLightEnvironment.Program, the palette light design's
#   owner call O6); unattached readers (mesh info/convert, Assets, gate 2's Hop A, the 2D floor plan) keep the 9,771
#   variant images. 2D map: lit floor plan, rows in EXACT integers (⛔ a float64 blend drops a row on 757 pixels); a zone
#   whose visible surface has a texture shift 8..31 keeps the height ramp (c0357b458 bound; retail 1..7).
#   Bucket B: ShadowkeyZoneTexturesRetailTests pins every zone's terrain and floor-plan digests; gate 2's Hop A checks
#   each light-row variant image at 128 x 128 (c0357b458; a 256 x 64 reshape of the same indices passed before).
#   ShadowkeyPaletteLightRetailTests (Bucket B): all 21 zones programmed and valid, and the control: at zero view
#   distance with the camera's cell out of range the vertex light gives the stand-in's row on every retail triangle (per
#   zone, mesh, texture and row). Against a v1 capture receipt the gate entry shadowkey-azra refuses with category
#   `lighting` until a new baseline is accepted. Not yet checked in the GUI.
# ⚑⚑ Shadowkey PLACED MESHES AND SKY READ from 6R51.APP (2026-10-27, investigators + binding verifier, `d1500069b`;
#   docs/formats/shadowkey-6r51-entity-composite-20261027.md): the mesh drawer 0x10056EB0 draws record vertex v at
#   E (s v) + (x, (s16) z - 64, y) in (x, height, row), E = Ry(Angle2 + 0x8000) Rx(+Angle0) Rz(-Angle1) (0x10073A70,
#   binary angles; the unique match of 1,296 products), s = s16 +0x5E / 256; in BMT's (x, row, height) that is the old
#   proper map with the record's x MIRRORED (36 of 36 yaws), so BMT's reader negates record x and writes each face's
#   corners (T0, T2, T1) (ShadowkeyRecordHandedness, every mesh document and the Assets preview) and PlacementMatrix
#   stays proper: Scale x RotZ(A1) x RotX(A0) x MeshToZone x RotZ(-A2) x T(x, y, (s16) z - 64), angles and scale read
#   s16, exact sines rounded once (the 8.8 table and its truncations not reproduced). ⛔ "The x mirror is not measured
#   (248 against 251)" is superseded: 375 of 380 thin doors hang in their doorways under the game's composite, 19
#   without the mirror; an all-vertex blocked score cannot tell them apart. The -64 (0x10057190) hits every entity but
#   the camera's own (no kind, model or models.txt term). Heights: 1,467 of the 1,531 kind-2 rows on open cells are
#   stored exactly 128 above the engine floor 0x1001BD50 (integer bilinear under cell flag 0x04, else the flat +2;
#   ShadowkeyFloorQuery), the mob move clamp's target; that the clamp runs only while a kind-2/7 mob moves and that
#   SetMob writes stats only are PARTIAL, so nothing settles a placement at load: under the read rules 1,256 of the
#   1,531 creatures stand 16 to 64 above the floor at frame 0 (rats +42); 157 float higher and 98 sink (the drawn frame
#   +0x70 >> 8 and a device capture are Open). Id-1 .ent rows (42, two a zone) are the camera start (0x10025C64) and an
#   id below 1 creates nothing: neither is composed (their 2D dots stay). Sky: the same E with +0xB6 - 0x4000, scale
#   0x200, lifted 270 from the eye (SkyMatrix: rows [0 -2 0] [0 0 2] [-2 0 0], t (0, 0, 270)). Faces: one unconditional
#   screen-winding cull (0x100566D0): single-sided; the 4 clockwise closed records show their insides in the game
#   (ReversedWinding is Information). Texels: point sampled (every Shadowkey sampler Nearest); ⛔ a mesh skin's v wraps
#   at the WIDTH, not h (one mask, 0x1005116C; Read only): startooth and urn (32 x 64) build 32 x 32 images, the unshown
#   rows in bmt.shadowkey.mesh.unshown-rows, whole-row chunks of at most 120,000 texels, each with its exact source
#   extent and SHA-256 (ShadowkeyModelNativeState.UnusedValuesPerRow;
#   ShadowkeyMeshModelReaderTests.ALargeTallSkin_RetainsEveryUnshownTexelInBoundedNativeRows). Not modeled: flags +0x86
#   (taken as clear, Inferred), the drawn animation frame (frame 0, or since `2bf1ef0de` an Init PlayAnimation's
#   sequence start: SCRIPT STATE below), the deck rule 0x1001BEAC. Bucket B: ShadowkeyEntityCompositeRetailTests (since
#   `2bf1ef0de` at each row's Init frame and scale; no pin moved).
#   ⚠ OPEN owner calls: D9, the walk collides with the placed meshes, so the doors in their doorways now block it (the
#     review page recommends walking through doors, kind 11 left out of the walk, as Arena's doors are passable; not
#     decided, so doors stay colliders until the owner answers); D10, props sink where they are stored low, faithful
#     under the read rules (of the composed kind-1 placements, 800 sit more than 64 below the floor and 1,172 between 16
#     and 64 below; weaponrack.bin puts 846 of 2,940 vertices into walls), recommended: keep the game's placement; to be
#     acknowledged before the capture is re-accepted.
# ⚑⚑ Shadowkey SCRIPT STATE AND ARRIVALS READ from 6R51.APP (investigators + binding verifier 2026-10-27/28,
#   `2bf1ef0de`; docs/formats/shadowkey-6r51-script-state-20261028.md): InitLevel loads a row's script only when the
#   .ent field's char two before its end is '.' (2,443 of 8,216 created rows, 508 files; entities.txt names are never
#   loaded there), creates no entity for entity id 1 (the 42 start rows) and runs every Init once at zone load, after
#   every entity exists, before the first tick. Init literals, the last unconditional one winning: SetSkin = byte,
#   0-BASED, unchecked (1,384 / 904 nonzero; 1-based admits 904); SetScale REPLACES the .ent scale, s16, drawn
#   (v x s) >> 8 floored (96 change; multiply 90); SetModel = a <zone>_models.txt SLOT (both retail calls no-ops; not an
#   entities.txt id); SetName = a 0-BASED StringTable id (default 14 "Unnamed"; strings refused); PlayAnimation sets the
#   frame, PlayAnimationOffset only arms rand() & 15 (delay 0 never plays); ShowEntity(false) sets bit 0 of +0x60
#   (vtable +0x58 0x100A2148), which the entity draw 0x10065008 skips (lothcav rows 46, 190; the skip read by one reader
#   in the investigation, not independently verified). Comments // and /* */ are stripped (keeping them moves 40 skins,
#   52 models). Start: with no arrival pending the camera takes the LAST id-1 row (ffarena's two differ:
#   pitch -50 then 0); a new game opens azra there (row 216, feet (30346, 11904, -3840), yaw 25600).
#   GetPlayer().SetCameraStart(x, y, FEET z, pitch, yaw, roll) after a level load in the same block (49, all 21 zones;
#   16 Level., 33 receiver-less, whose dispatcher is Inferred) replaces it at the next InitLevel. Eye = feet + 650
#   (world+0x1A, posture 1), not 819 (feet - 650 clears 2 of 42 starts). Yaw = binary angle, forward (sin a, cos a) in
#   raw (x, y) (its premise Assumed: 10.3 degrees median against the return exit), map heading a - pi/2. ⛔ .zon rows are
#   stored (x0, H - y0, x1, H - y1) and tested x0 <= col < x1, H - y1 <= row < H - y0: drawn inclusive and unflipped
#   they sat a median 92.7 tiles from their arrivals (2.1 in the game frame: the verifier's cell-to-cell control over
#   46; the Bucket-B pin is the investigation's point-to-area 91.87 / 1.58 over 47). BMT: ShadowkeySimkinScript (literal
#   calls only, no interpreter), ShadowkeyInitState, ShadowkeyPlacementState (the zone reader and the world source
#   resolve scripts through ShadowkeyScriptFiles' one ordinal-first index); the zone document composes each row at its
#   (slot, skin, frame) and scale, Init-hidden rows in the default-off layer set shadowkey.zone.hidden-at-load, state in
#   bmt.shadowkey.zone.placements v2 (rows of at most 1,024 placements, closed early when the next record would pass the
#   native payload character budget, so no Init expression or note is cut;
#   ShadowkeyZoneModelReaderTests.LongParsedScriptStates_SplitPlacementPayloadsWithoutLosingValues),
#   cut2-shadowkey-expectations/3; the world scene is the zone geometry (terrain + sky, GeometryElement first,
#   4000000000000000#0, ShadowkeyZoneModelReader.ReadGeometry) plus one instance per created row (id = its 2D marker,
#   key shadowkey/slot/<slot>/skin/<skin>[/frame/<f>], Disabled when hidden), opens at the last id-1 row with the 650
#   eye; the 2D map shows the start, the arrivals and each trigger's destination, names from stringtable.eng. Stated:
#   SetScale(Random(...)) keeps the .ent scale (35), idle animations at their start frame, calls outside Init not run,
#   pitch and roll reported not applied, speeds and jump the shared defaults. Open: the creation skin and frame,
#   Simkin's string compare (lothcav "exit"), the level-script file rule, world+0x5C0, [sp+0xCC]. Bucket B:
#   ShadowkeyScriptStateRetailTests (census, per-zone state digests, keys, eye, arrivals, exits). Validated by the
#   commit's windowless azra default-start capture: 281 instances, 33 models, none missing; lighting, gameplay, GUI and
#   saved-format qualification are open. The script-state design's owner calls O1 to O6 are recorded at its
#   recommendations (the start is the last id-1 row; placements face by PlacementHeading, the start and arrival markers
#   at a - pi/2; labels from the in-game name, else the script's; lothcav's two ShowEntity(false) rows Disabled;
#   lothcav's case-folded "exit" shown and marked as reached only if Simkin folds case; English); D9 and D10 above stay
#   open.
# ⚑ Oblivion PSP WORLD MATERIALS AND LIGHTS READ from the EBOOT (`c4c75c04`; materials investigator + binding
#   verifier, TestOutput/oblivion-psp-materials-verify-20261014/REPORT.md section 3;
#   docs/formats/oblivion-psp-world-materials-20261015.md): the GE samples by the BOUND RASTER's +0x68 word, never the
#   material's (0x1103 -> nearest; RW mirror REPEATS); a MIPMAP raster's GE levels come from its WIDTH (128 four,
#   64 three), sampled only under a mip min filter and carried as authored mips; Blend / Mask / Opaque over those
#   levels (2007-1-31 835 / 506 / 15,341; level 0 alone is the near miss). Every world material is unlit with the GE
#   lighting baked per sector into the vertex colors: unlit = material x prelit ALWAYS (not only with 0x40); lit (the
#   zone's own CColorLight world lights, flags & 2) = prelit + trunc(255 A [x M with 0x40]) + DMC x light x N.L,
#   greybox Pp 0 (2007-1-31: 43 of 72 zones lit, Rhalta_2 +30); a world without flag 0x20 draws every sector unlit
#   (0x1F3848, none in retail). ⚠ 2007-4-27 lights put a NAME at command 0; the layout is decided ONCE PER PACK
#   (Assumed: retail cannot tell it from a per-zone choice). Binding READ for all six builds (TEXTURE BINDING block
#   above). ⚠ Shared lowers no blend + alpha test pair: the GE state (ALPHA 0xDF000032 with ATST 0xDBFF0006, depth,
#   cull, draw order) is a native row (bmt.oblivionpsp.world.render-state). The 2D map's stored-color picture keeps
#   the stored colors (owner call); its default picture is the top view (`815afdca7`, Oblivion PSP WORLDS above).
# ⚑ Oblivion PSP FRAME CLEAR READ (classic-frame-clears-20261022.md section 4): the 2007-1-31 camera controller
#   clears every frame (0x21162C; calling it RenderWare's camera clear is Inferred) to zone+0x154, the zone's LAST
#   CZone command 6 R, G, B (reader 0x889A0 slot 6; alpha ignored; none = black, 0x87D74):
#   OblivionPspWorldZone.ClearColor, strictly 4 bytes. Slot 6 also found in 2006-11-21, 2007-1-11 and 2007-2-1
#   (their clear path Assumed); 2006-6-9 (17 CZone commands, not 18) and 2007-4-27 Open. A CSkyDome (22 of 72
#   zones) draws over it first, as Shared's camera-centered sky; the display's 5650 or 8888 format is Open.
# ⚑ A CONSOLE DISC IS AN INSTALL too: `stats <FALLOUTBOS.iso>` works on Fallout: Brotherhood of
#   Steel (2004, PS2). `ClassicSourceProbe.TryDetectDiscImage` mounts the ISO through the archive
#   probe chain and matches the profile markers (SYSTEM.CNF + DATA\ALL.DDF) against its ENTRY
#   NAMES, exactly as a J2ME JAR is claimed. Gated on three cheap signatures (the ISO9660 `CD001`
#   descriptor at 0x8001, the XDVDFS descriptor, the CHD magic) so an ordinary file never pays for a
#   mount; ⚠ a raw 2352-byte .bin or a .cue passes none. ONE rule decides which disc images ARE
#   installs (`ClassicSourceProbe.TryDetectDiscInstall`, 2026-10-15): Brotherhood of Steel's discs,
#   the Oblivion PSP UMDs and the Arena v1.07 CD; an image of any other game is refused with the
#   rule's reason by `stats`, Explore and `render classic-world` alike.
#   Yields 6,230 records: BOSD (2,243 master object definitions from DATA\ALL.DDF) + BOSL (54
#   levels with a per-class census) + BOST (3,933 dialogue/UI strings). ⚑ **The `.SDB` beside a level is the NAME TABLE for its
#   `.DDF`** — 7,383/7,383 of a level's strings name one of its records, and the union of all 56
#   databases names 42,350 of the 43,006 (98.5%). The record's leading dword is a CLASS that
#   predicts its size: 0 Actor, 1 World object, 2 Weapon, 3 Inventory item, 4 Throwable,
#   5 Particle emitter, 6 Effect, 8 Level, 9 AI behaviour, 10 Light, 11 Beam effect, 12 Debris
#   set, 13 Trap (7 unused). Those names are READ OFF THE SDB, not guessed — type 9 holds
#   "RangedBasic"/"DuckAndCover", type 0 the player characters Cyrus/Cain/Nadia.
#   ⚑ The payload ECHOES its directory key at +4 on 43,006/43,006 and the reader ENFORCES it.
#   ⚠ A per-level .DDF is 99% byte-identical to the master (40,365/40,763), so only the 2,243
#   master definitions are emitted; the 398 that differ are counted as `OverridesMaster`.
#   ⚠ Names come from the SIBLING database first — 63 hashes carry DIFFERENT text in different
#   databases and are left UNNAMED rather than resolved arbitrarily (1,524 of 2,243 named).
#   ⚑ The 3,933 SDB strings that name NO record are the game's DIALOGUE and UI prose.
#   ⚑⚑ **AUDIO: `_S.CLP` is a bank of complete Sony `.vag` files** (`BosSoundBank`) — a RESIDENT
#   (256-byte page) clump whose every section is a 48-byte `VAGp` header plus PS2 ADPCM blocks
#   (byte0 = shift|filter<<4, byte1 = flag, bytes 2-15 = 28 packed 4-bit samples). Measured over
#   all 55 banks: 3,430 sections, `VAGp` magic 3,430/3,430, `size == 48 +` the header's BIG-endian
#   data length at `+0xC` 3,430/3,430, and the clump's `+16 ==` populated slots 55/55.
#   ⚑⚑ **THE SAMPLE RATE IS IN EACH SOUND'S HEADER — BE u32 at `+0x10` — AND THE GAME READS IT**:
#   `0x0019AA18` byte-swaps it and returns `(rate << 12) / 48000`, the SPU2 pitch sent as
#   `sceSdSetParam(voice | SD_VP_PITCH)`. ⛔ NO CONSTANT IS RIGHT and the old "22,050 and 11,025
#   both fit the durations, so the reader states it as an ASSUMPTION" is REFUTED: 16,000 Hz
#   x1,466 · 18,000 x1,250 · 22,050 x567 · 14,000 x57 · 12,000 x28 · 24,000 x18 · 22,000 x11 ·
#   a tail to 1,000-32,000 (20 distinct rates), and ONE BANK MIXES THEM (BAR_S 18k x17 / 16k x12
#   / 22.05k x5). 22,050 would be right for 16.5% of the sounds and 11,025 for none.
#   ⚑ Confirmed independently by `SLUS_205.39`: 32 `.vag` path strings plus "Couldn't allocate
#   aligned VAG body copy." (the body upload at `0x0019A870`, from `+0x30`). ⚑ And by a THIRD
#   implementation: ffmpeg's PS2-VAG demuxer reads the same rate off the same field, and its
#   `adpcm_psx` decode peaks within 6 LSB of ours (oracle only — no source read, nothing ported).
#   ⛔ The earlier reading — a flat 16-byte block run from `+4096`, sounds split on terminator
#   pairs — is SUPERSEDED. It found a sound only where a block flagged 1 followed IMMEDIATELY by
#   one flagged 7 closed it (54/55 banks; GLOBAL_S's 7 version-32 loopers are the exception; ⚠
#   either flag ALONE fails — flag-7 alone 15/55, flag-1 alone 2/55), it never saw the headers,
#   and it had to leave the rate open. Keep the 1/7 pair as a sanity check, never as the locator;
#   the header walk is exact on 55/55.
#   ⚠⚠ **THE LAST BLOCK IS A MARKER, NOT AUDIO** (measured 2026-09-07): 3,423 of the 3,430 sounds
#   close with the byte-identical block `00 07 77 77 ... 77`, and the dummy nibble 7 at shift 0 with
#   no filter decodes to 28 samples of a CONSTANT +28,672 — 87% of full scale, a CLICK on the tail
#   of every export. Flag 7 appears nowhere but the last block (0 of 1,875,914) and the dummy block
#   appears nowhere but last, so stopping at it is EXACT, not a heuristic. On a short sound the
#   click was the loudest thing in the file: FS_Linoleum_1's peak fell 28,672 -> 24,383 and its RMS
#   4,306 -> 3,033 when it stopped being decoded. ⚠⚠ Peak/RMS/zero-crossing stats and a
#   "frames % 28 == 0" check CANNOT see this — the marker is itself a whole block. The 7 sounds
#   without it are GLOBAL_S's version-32 loopers (flag 3). ⚠ Every sound's FIRST block is sixteen
#   zero bytes (3,430/3,430) — the init block; it IS audio (28 samples of silence) and is kept.
#   ⚠⚠ The block-shape test ("are the 16-byte blocks VAG-shaped") CANNOT discriminate — it scores
#   99.5% on a sound bank AND 96.4% on a texture section, and was used once to publish a WRONG
#   refutation. What settles it is the zero-rate per byte position mod 16: position 1 is zero on
#   0.92-0.99 of blocks while every other position sits near 0.09 (a u16 array would make ALL odd
#   positions zero-heavy).
#   ⚑⚑ **The `.CLP` CONTAINER IS SOLVED AND ALL 227 SHIPPED CLUMPS PARSE — every family, not just
#   `_T`** (`Core/Formats/BrotherhoodOfSteel/BosClumpFile`, RE'd off the game's two loaders:
#   `0x0013F4A0` streaming, `0x0013F750` resident). LE. Header, 0x18 B: magic `CLMP` (the bytes
#   are `50 4D 4C 43` — CLMP only read LITTLE-endian) · `+4` zero · `+8` PAGE COUNT · `+12` the
#   **CRC-32 OF THE HASH-TABLE BYTES** (zlib CRC: poly 0xEDB88320 reflected, init -1, final
#   complement, built at run time by `0x0013F1F8`, taken by `0x0013F280`) · `+16` the entry count
#   `n` · `+24` an ASCII string table the game never reads. The HASH TABLE starts at
#   **`pageCount x pageLength`** and holds `1 << (1 + floor(log2(n + n/2)))` slots of **20** bytes
#   `(u32 tag, u32 startPage, u32 0 [runtime pointer], u32 size, u32 0)`; everything after it to
#   the 2048-aligned EOF is padding. Lookup: `idx = h & (slots-1)`, then `BosAssetHash.Rehash` for
#   at most 60 probes. Section offset = `startPage * pageLength`.
#   ⚠⚠ **THE PAGE UNIT IS THE LOADER'S, NOT THE FAMILY NAME'S**: 4096 B for the streaming loader
#   (the 54 `<lvl>_T.clp` plus the six CLUMP.DIR clumps va1/sfx/hud/movies/armor/sound), 256 B for
#   the resident one — 54 `<lvl>.clp`, 55 `<lvl>_S.clp`, 43 `pc\<char>\*.clp` and 15 more under
#   `DATA\` (global, global_s, inventry, inv_swap and the six character pairs).
#   ⚑ **The CRC DISCRIMINATES**: exactly one unit reproduces `+12` on each of the 227 clumps — 60
#   at 4096, 167 at 256 — never both, never neither. Gates, each **227/227**: populated slots ==
#   `+16`; and sorted by start page the sections form an UNBROKEN PAGE CHAIN from page 1 ending
#   EXACTLY at pageCount. (Re-measured independently 2026-09-07 straight off the ISO.)
#   ⛔⛔ **Three readings recorded HERE until 2026-09-07 were WRONG**, corrected above: (1) "the
#   last 2048 B are the SECTION TABLE" — the table is at `pageCount x unit` and is `slots x 20` B
#   (BAR_T's is 160 B); it merely ENDS inside the final sector on 196 of 227 (it STARTS inside on
#   only 80), which is why the reading looked settled. (2) "`+12` is a hash" — it is the CRC-32 of
#   the table, 227/227. (3) "`BAR.CLP`/`BAR_S.CLP` do not satisfy the size relation, so `+8` means
#   something else for those families and they are rejected" — same field, 256-byte pages; both
#   parse cleanly. ⛔ `len == pages*4096 + 2048` is NOT a family test either: it holds on 55 of
#   227 — the 54 `_T` **and SOUND.CLP** — and separates nothing. Use the CRC. Two further refuted
#   readings: field 2 as a "kind" (fits 50/50 — it is the START PAGE), and "sections tile in TAG
#   order" (summing page-aligned sizes is ORDER-INDEPENDENT, so that test could not show order at
#   all; 28/50).
#   ⚑ In a `_T` clump exactly ONE section is nothing but known `.SDB` hashes — the NAME TABLE,
#   54/54, 8,010 entries (`BosClumpFile.TryFindNameTable`). ⚠ Its PAGE VARIES: the four `WARE_*`
#   levels carry theirs LAST, so SEARCH the sections, never a fixed offset.
#   ⚠⚠ The string table has NO count and NO empty terminator: BAR_T follows its two paths with
#   `9B 8C 9D 8E 9F` then a UTF-16 `KERNEL32.dll`, which a naive ASCII walk reports as eleven
#   single-letter strings. The walk stops at the first non-printable byte — a heuristic bound.
#   ⚠ Section CONTENTS are typed by the `.DDF` field that references them (`0x00140548`: 1 mesh
#   `.vif`, 2 texture `.tex`, 3 sound `.vag`, 4 `.anm`, 5 level `.lmp`, 8 font `.fnt`) or by a
#   content probe (`BosTexture.IsTexture`, `BosSoundBank`; meshes `BosPs2Mesh`/`BosXboxMesh` since S8);
#   the animation (.anm, type 4) sections decode since S9c (`BosAnimation`, spec 15.5).
#   ⚠ `archive list` prints only the first 100 of the disc's 352 files — NEVER use it for a
#   census (that error made every figure in an earlier BOS count wrong).
#   ⚑ BoS LEVELS (plan docs/design/bos-level-implementation-plan-20261007.md; spec docs/formats/bos-level-worlds.md; CLEAN ROOM:
#     never open bgda-explorer). S0 + S1 landed 2026-10-11: BosClumpFile.TryOpen(stream, name) reads the header, the slot table and
#     page 0 only (a _T clump reaches 37 MB) and ReadSection(stream, section) one section; BosLevelLocator finds
#     <root>/<chap>/<code>/<code>.DDF ignoring case with exactly one class-8 record (BosLevelRecord); the console from CONTENT
#     (BosWorldFile.TryDetectPlatform), never the extension; the long name by BOTH hashes (BosLevelLongName; ⛔ the directory code
#     alone verifies only 9/54 PS2 and 14/53 Xbox, not the plan's 15), the pack by <long>.tex, else by the world's cell table.
#     PS2 54 levels load, Xbox 53 (LAB_2b: "the Xbox disc ships no world"); ALL.DDF is the master table (85 level records), not a
#     level. BosWorldFile validates every offset; the region census is clean on all 54 + 53 worlds (spec 3.2 order).
#     RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build() resolves the PS2 tree.
#     S2 landed: BosVifStream (VIF1 walk), BosVifBatch (the VU double buffer read BY ADDRESS: a batch's input below 0x80, its
#     UVs at 0x81 + NREG x slot after its MSCAL), BosStripAssembler (spec 6.4 slot replay; counts undefined slots, never
#     throws), BosElementPlacement (rule 5.1): 64,919 PS2 batches all fill, 80,212/80,213 elements in their box (BAR 22 the
#     misfit). ⚠ Retail cannot tell copy-then-place or both-sources-first from their rivals; only the synthetic tests pin them.
#     S3 landed: BosWorldTexturePack (a chunk per cell, K at +0, descriptors 0x40/+0x10 PS2, 0x38/+0x08 Xbox, an element's
#     own +0x34 cell and +0x30 offset) + BosWorldTextureCodec; ⚠ a palette block stores 18 first-index but 17 largest-code
#     entries (spec 9.5 corrected); every PS2 (79,449) and Xbox (76,342) descriptor decodes.
#     S4 landed (`6bda3bbb`): the PS2 scene reader `bmt.bos.level` (Core/Modeling/Scene/BrotherhoodOfSteel/): `scene info|convert`
#     on a loose .DDF (clumps beside it, up to two directories above, then --data-root), a directory batch, or a PS2 .iso/.chd
#     with --entry DATA/C1/BAR/BAR.DDF (`--all` refused on a disc image). One node per drawn element at [R | R p / 4], triangles
#     faced by the stored normals, everything double-sided (mirrored elements keep det -1), water at pz / 4, positions as
#     scene.markers, light names native. BAR 425 elements / 90,404 triangles; all 54 levels compose (largest LAB_2B 3,274).
#     ⚠ A scene directory batch names outputs that share a stem by their whole file name (BAR.DDF.glb beside BAR.CLP): the
#     model planner refuses a WHOLE batch on one output collision. ⚑ All 54 retail levels convert to GLB since BMT 4964e49b
#     (Shared 799ea467) and pass the Khronos validator with 0 errors/0 warnings: one node, mesh, material and image per element
#     (BAR 3,711 fidelity rows) overflowed Shared's 4 MiB carrier until Shared grouped repeated element rows (schemaVersion 3,
#     its docs/glb-fidelity-summary.md), hashes included. Explicit tool: BosLevelSceneGlbTool -> TestOutput/bos-level-glb.
#     S5 landed (`cc27e9a8`): the Xbox branch (BosXboxWorldMesh: 16-byte record and vertices, one strip over
#     the whole index count minus stitches; UVs through the power-of-two texture, spec 7.4; the P8 water texture with its
#     stored alpha; GLOBAL_X/INV_SWAP in a second load pass): 53 Xbox levels compose, LAB_2b refused; an XDVDFS image (.iso,
#     .xiso, .chd) is a scene container by its own descriptor. ⚑ The Xbox loader's 1.3 saturation boost IS drawn
#     (`9acda8df`, bmt.bos.level.xbox-saturation/2; read and emulated, both loops equal
#     BosXboxTexture.BoostPaletteEntry on all 16,777,216 colors): every palette entry boosted BEFORE the vertex color and
#     the alpha rule, never a lit palette; the rows keep the stored colors; the display gamma ramp is not applied (owner
#     decision). The scene declares RightHanded (V-HAND basis; no coordinate change).
#     S8 (`4b903a64`): `.CLP` is an archive family (above); bmt.bos.mesh.ps2 (BosPs2Mesh: 2,356 sections,
#     the weight walk exact at n + 2 on 10,209 batches, shell normals iff flag 0x20) and bmt.bos.mesh.xbox (BosXboxMesh
#     corrected to spec 15.3: N segments, the T table at +0xAC, two batches; ⛔ no LOD rows). Positions / 16 on BOTH
#     consoles (the Xbox stores the PS2 twin's integers, 305,257/305,257). ⚠ On retail the old one-strip reading drew the
#     same triangles: only the synthetic tests separate them. The legacy BosXboxMeshGlbExporter is retired
#     (`6eec3677`): one decode path, `mesh convert --entry` through bmt.bos.mesh.xbox and Shared's writers.
#     S9 (`2250650b`): placed objects (classes 1, 2, 3, 13; 7,799 PS2 / 7,701 Xbox) at world = p + s Rz(2 pi
#     (a + 0x4000) / 65536) (v / 16) (V-OBJ), one document per (mesh, texture) pair, default-visible submeshes only, +0x30 = 0
#     skipped; containment 7,755 (rival unit / 4: 3,298, and only z discriminates it); the yaw sign by vertex coincidence
#     53,153 vs the flip's 36,340. S9b (`2891ea57`): actors (class 0; 2,568 / 2,501) in their BIND
#     POSE, the stored skinned vertices / 16 with identity bones, which is what the engine draws with no active animation
#     channel (0x0012A6E8 falls back to the 64 identity bones 0x0012A7E8 builds); facing open space beats the sign flip
#     1,217 to 680 (⛔ floor contact cannot see the yaw, 229 vs 191). S9c (below) poses them at frame 0 of
#     their rest animation and draws their first weapon; the scale jitter (1,665 PS2 actors) is not applied.
#     ⚑ Alpha READ (V-ALPHA + OBJ-ALPHA; docs/formats/bos-texture-alpha-20261012.md): world cutouts (flag 0x400) keep
#     (At x Af) >> 7 < 0x2F (LOW alpha solid; the dirty-room GEQUAL is wrong), plain surfaces DARKEN by As, flag 0x10
#     weights an additive env map; Af = the record's +0xD3 unless the start script's setGlobalAmbient overrides it
#     (DCKS_1/2/3, MILL_2: 0x80); object alpha is transparency (LESS 0x7F).
#     S7 (`9034168e`): the ground patches are the scene.collision layer: one node per drawable record
#     placing its patch's TERRACED mesh (each sample a flat square over its cell [4i, 4i + 4), as the point query 0x001A92A8
#     reads it: floor(u x 0.25); equal neighbors merged; one primitive per sample class) by the record's exact inverse frame;
#     the highest-match choice in native rows; BosGroundQuery is the read query. ⚠⚠ It rounds every float32 result TOWARD
#     ZERO (the EE FPU): spec 14.4's 17,774 reproduces only to nearest, the engine's arithmetic gives 17,873, and the stored z
#     side with it 80 to 1 where the two split. ⛔ An interpolated height field fits WORSE (17,355) and prefers the wrong
#     center; ⛔ the placement z cannot separate the 4i center (1,323 vs 1,187): the read does. ⚠ A world view draws
#     default-off sets: hide scene.collision there. Turned on in a 3D view (Layers), it draws class-colored outlines (MASK
#     over one 16 x 16 border image per class, one outline per sample cell) with a view-depth offset of 2 units plus 0.1%
#     of the view distance toward the viewer (`bmt.bos.level.ground/2`; census B0a: C 0.492, S 0.158, rule P2; DESIGN-v2
#     8.2). ⚠ `scene convert --include collision` writes the same materials, but no writer executes the offset (Degraded:
#     GLB `material.view-depth-offset-unrepresented`, Blender `view-depth-offset-unrepresented`), a Blender package keeps
#     the MASK, and a GLB writes the outlines OPAQUE, the solid class color (`material.alpha-undeclared`: Shared reads the
#     undeclared blend and alpha test as disabled). S6 (`4510fffe`) previewed a level .DDF/.CLP in Explore > Assets; it is
#     RETIRED (assets preview rework B2, TestOutput/assets-preview-rework-20261016/DESIGN-v2.txt): a level file (PS2 folder
#     or disc image, Xbox tree or XISO) shows a card whose Open in Map Viewer (Ctrl+Shift+M, the gallery menu) opens the
#     level's 3D scene in Explore > Maps (its map when the scene fails), disabled with the catalog's reason where there is
#     no map (Xbox LAB_2b). The native document preview is Shadowkey's alone; an adoption's diagnostics go to the log.
#     S10 (`b7014957`, BosWorldAlpha + BosLevelAmbient): cutouts MASK 0.5 over a coverage tRNS
#     keeping (At x Af) >> 7 < 0x2F; plain palettes darkened c + floor(-c As / 128) per level (exact: no descriptor,
#     palette block or pack is shared across classes or levels); flag 0x10 keeps its base and splits its 1,707 post-FLUSH
#     darkening batches into '/darkened' primitives (156 elements). Af = record +0xD3 overridden by a first-visit
#     start-script table keyed by the RECORD KEY (the long name's name hash, never the directory code), 16 levels,
#     reconciled with V-LIGHT; the Xbox reads a = (a' + 1) >> 1 back (Assumed). ⚠ Plain images declare Opaque, not
#     Auxiliary: Shared refuses an Auxiliary image in both lowerings, so the reader lowers the alpha itself.
#     Object alpha (`140bba4a`, BosObjectAlpha): per (mesh, texture) document by the mesh's
#     ALPHA_1 class, its batches' PRIM (0x11C = blending off: apple, hardwood, Chain-Link Gate) and the texture's UPLOADED
#     texels: 0x01 OPAQUE / MASK / BLEND over 1 - At/128, 0x09 and 0x29 opaque apart from holes, 0x48 ADDITIVE over
#     At/128 (`ad9256013`, rule object-alpha/2: Shared's SRC_ALPHA / ONE, no depth write; the game's 44 depth-writing
#     Glowing Radscorpion placements are the one depth deviation (524 placements on each disc, 480 without a depth
#     write: BosLevelSceneAdditiveRetailTests); the sum runs in linear light, the GS adds display codes; ⚠ the objects
#     are lit (unlit false), so a GLB takes Shared's brightness-alpha BLEND fallback, material/alpha Degraded
#     material.blend-rendering-unverified (Read in ModelGltfBlendPreparation at the unchanged Shared pin; no test pins
#     the GLB route), until Shared request S-1 lands); PS2 185 of 1,496 documents no longer opaque; the Xbox class and
#     blending from BosObjectAlphaTable (flags & 0x18 misses 12 tags); record +0x08 bit 4 (no depth write) is counted,
#     not drawn.
#     S11 (`abfa8d6c`; V-LIGHT investigator + verifier, docs/formats/bos-vertex-lighting-20261013.md):
#     the world vertex color Cf = min(255, B + A + floor(sum C att)), att = clamp(1 - d^2 / r^2, 0, 1), bit-exact (VU1
#     toward zero); B = BosLevelAmbient's start state, A = record +0xC0..+0xC2. ⚠ The FIRST THREE lights the grid lists,
#     not the nearest (a hoisted sort key; 3 retail elements list four); lights from the placement walk (class 10,
#     class-6 effect children) plus LAB_4's start-up hides and DCKS_1's start light. ⛔ COLOR_0 cannot carry Cf (linear,
#     capped at 1.0; 18.24% of PS2 pool vertices exceed 0x80), so it is BAKED: palettes exactly on 70,972 of 80,213 PS2
#     elements, truecolor texel-center PNGs on the 9,241 varying ones (approximated); GLBs about 3.5% larger (estimated).
#     The Xbox draws the PS2 rule (Assumed): its own chain, the four nearest lights x max(0, N.L), no A, is not drawn.
#     Units (`9acda8df`): the BoS world unit is an Assumed INCH (0.0254 m; the drawn sizes fit
#     people only at the inch, 10 of 10 size checks and 3 of 3 speeds; the gravity 32.1522 ft/s^2 x 24 is 1 g only at
#     the half inch); every BoS GLB is in meters.
#     Automap (`ce0a9b7c`; BosAutomap + BosAutomapPlacement + BosLevelWorldMapBuilder; V-PSMT4 investigator + verifier
#     2026-10-13): world +0x6C. PS2: flags 0x2450, a 16-word CLUT (index i = word i), texels routed on the second
#     BITBLTBUF DPSM: 0x14 one low-nibble-first stream (10 levels, no row padding), 0 the PSMT4 pages' memory image (44,
#     closed form, one or two IMAGE packets); Xbox P8 (alpha read as a' / 2, assumed). Explore > Maps shows it as one 2D
#     layer (fully revealed, north up, placed by spec 13.4: 112/112 Player1 starts on drawn texels) beside the textured
#     top view bos.top (`ad9256013`; the scene document the 3D view draws, up-facing fronts, scene.collision hidden;
#     visible by default; BAR's world keeps 37,019 PS2 / 37,018 Xbox of its 90,404 triangles after the document's
#     float32 placement), bos.lighting (S11 Cf alone, 0x80 = code 128, world elements only, cutout holes filled) and
#     bos.height (the highest drawn surface, a gray ramp per level; BAR's world alone spans -2 to 134.75 on PS2; the
#     ground tables' walkable height is another layer, not drawn: they agree within 0.5 on 8% to 49% of texels), one
#     exclusive group bos.raster, streamed through TopDownTileSource at 4 px a unit with the reduction bounded at 2
#     steps (TopDownBuildOptions.MaximumReductionSteps; a coarser level is a 4 x 4 box of its base level), with the
#     starts as markers, the placed objects (bos.objects) and actors (bos.actors) as markers sharing their 3D instances'
#     ids; actors and their held weapons stay out of the top view (owner call O-4). ⚠ The automap traces the GROUND
#     PATCHES, not the drawn top (chamfer BAR 0.53 vs 2.79): register a layer against the ground, never pin an exact
#     overlay (the 13.4 center leaves up to 6 texels, LAB_3B). docs/formats/bos-map-layers-20261028.md. Bucket B:
#     BosLevelWorldAutomapRetailTests, BosLevelWorldTopViewRetailTests, BosLevelSceneAdditiveRetailTests.
#     S9c (`1d94cbb8`; .anm and Xbox-hardpoint RE, each investigator + verifier,
#     docs/formats/bos-actor-animation-20261013.md, spec 15.5): actors rest at frame 0 of their rest animation and hold
#     every weapon they spawn on BOTH consoles (up to three; the 24 dual-wielders per console add a left-hand weapon)
#     (BosAnimation, BosAnimationSampler, BosSkeletonPose, BosActorAnimationSets, BosActorRestAnimation; BosMeshPose
#     skins the S8 builder's emitted vertices; BosMeshHardpoint: object x M_bone x H,
#     H's COLUMNS X|Y|Z|T, settled on data 7 of 7). ⚑ Hardpoint tables hold 32 entries on BOTH consoles; the Xbox
#     locator is +0xA5 (x 16; +0xA4 is the variant table, +0xA6 is never read), the selector the weapon mesh's +0x13
#     (signed) on both; the 32-entry tables are byte-identical across the consoles (598 of 598).
#     ⚠⚠ The actor record's sets are walked in the FILE layout: set 0's slot 0 at +0x21C, the next set 0x118 + 16c later;
#     the memory stride 0x11C read off the file ends at the record end on only 221 of 376, and S9b's +0x218 is the stance
#     word (0 of 376 parse). ⚠ An .anm's tables are read THROUGH its header pointers (+0x08 the pose, quaternions w FIRST;
#     +0x0C the offsets, folded last: M = N T(o); +0x10 a depth STACK, not parent indices). ⚠ The toward-zero float32
#     rounding is a MODEL (every self-consistent model reproduces its own emulation): double here, within 1 LSB.
#     Retail: 2,568 PS2 and 2,501 Xbox actors posed; weapons drawn 1,047 PS2 and 1,045 Xbox (the 1,023 / 1,021 stance
#     weapons, each Xbox one matching its PS2 twin, and 24 left hands), the 5 empty CRB_2 hardpoints diagnosed on both.
#     ⚑ Read 2026-10-14 (bos-weapons-re-20261014 + verify; `acd67880`): every spawned weapon
#     is the actor's child, drawn right after it with its owner's pose and matrix; the weapon record's scale never
#     reaches a held weapon (actor-weapon/3); the rest timing is read (actor-pose-assumed/2). ⛔ The arm pose the owner
#     reported on Ruby (2026-10-14) is the reading the .anm RE rejected: BMT draws the game's pose
#     (bos-ruby-arm-re-20261014 + verify); a stretched dual-pistol raider was the investigators' Python render, not BMT.
#     World adapter (`2e4c5836`; walk RE investigator + verifier,
#     docs/formats/bos-player-walk-20261013.md, spec 12.1): every level of either disc in Explore > Maps and `render
#     classic-world` (Core/Worlds/BrotherhoodOfSteel/BosLevelWorld*; the PS2 build folder, the Xbox extracted folder or
#     either disc image, which Explore now opens with its game profile); 54 levels per disc (Xbox LAB_2b listed with its
#     reason), long names from <code>.SDB; the scene is the bmt.bos.level document, opening at the Player1 with "default"
#     (spec 14.4), feet on the floor search at 22.68 (the spawn re-snap 0x00143EE4). ⚑ The walk is the ENGINE's:
#     WorldSceneDocument.Collision = BosLevelWorldCollision, the radius floor search 0x001A98A0 (BosGroundFloorSearch: a
#     sample's CORNER strictly within r, bits 0/1 skipped, the patch +0x12 early-out KEPT, at most 63 records) and the
#     swept circle 0x001A9F38 (BosGroundSweep: bit 0 always, h >= floor(feet) + 12, NO dz term) plus the floor-rise stop;
#     no drawn geometry, no ceiling; Nadia (the engine's fallback): eye 49.5, 180/s, gravity 771.6528, jump 300. ⛔ The
#     point query 0x001A92A8 is never an actor's ground, and 0x001A9C20 is no movement test (an item scatter). ⚠ A single
#     shipped sweep with a walking frame's gravity dz blocks a rise of 11 that the game climbs (its body hovers 0.2 to
#     0.4 up): test 12 from the floor under the feet. scene.collision is off by default (ClassicWorldAdapter.HiddenLayerSets,
#     also in `render classic-world`); the 2D view's layers are above. ⚠ Placements are Marker-role
#     nodes: the world path lowers node roles in Shared (canonical 1a53a35d, pinned by `748731f4`), so every level opens
#     in Explore > Maps and `render classic-world`. Since Shared packs scene texture staging into shared 64 MiB
#     upload pages (canonical 1d2b9f18, pinned by `b5b9cdc1`; before, each texture had its own upload buffer, 64 KiB
#     aligned), 52 of 54 levels render per console (46 before: MILL_3, DCKS_1, DCKS_3, LAB_1B, LAB_2A and LAB_3A now
#     open; of the 46, 38 are byte-identical and 8 within capture noise). ⚠ LAB_1 still exceeds the 512 MiB texture
#     budget on both consoles (predicted 543.8 MiB: 233 MiB of staging peak beside 310 MiB of textures, so only
#     bounded staging or a larger budget admits it) and PS2 LAB_2B the separate scene buffer budget (Xbox LAB_2b has
#     no world).
#     ⚑ Per-object instances (`ad9256013`, docs/formats/bos-level-instances-20261028.md): the scene places one
#     WorldSceneInstance per part the scene reader reads (BosLevelSceneModelReader.ReadParts; Read is Compose over the
#     same parts, one decode path for scene info/convert), in its composition order: the world (0x40.., <level>#world),
#     every placed object (0x02 | placement index) and actor (0x03 | index), every drawn held weapon (0x04 | slot << 16
#     | actor index; 1,047 PS2 / 1,045 Xbox) at the composition's transforms
#     (<level>#object/<#MESH[/#TEXTURE][@#ANIM]>), the ground (0x40..01, <level>#ground, its scene.collision set). A 3D
#     click inspects one (BosLevelWorldElementTable: class, record, mesh and texture homes, alpha, pose, weapons with
#     hardpoints; the 5 CRB_2 empty-hardpoint weapons get no instance and no marker, owner call O-7, and are listed with
#     the reason); the bare level key still composes the level (a fresh read). The 2D map's bos.objects and bos.actors
#     markers carry the SAME ids, decided by the placed-object pass's own record checks (BosLevelSceneObjects.Precheck;
#     R14: exactly the placed outcomes on retail, PS2 7,799 + 2,568, Xbox 7,701 + 2,501); actors and held weapons are
#     out of the top view (O-4). ⚠ A scene load now reads the level's parts (a Preview read) before it builds the scene,
#     so a level the reader refuses fails the scene load (none on retail); the presenter's model loads hit that cache.
#     Bucket B: BosLevelWorldInstancesRetailTests.
#     ⚑ Frame clear READ (spec 17.4): both consoles clear to black every frame, not the viewer's 0.04 gray (PS2
#     0x0018C3D0, Xbox 0x00090070): BosLevelClearBackground (1 x 1, no clock; seeds a pane's sky counter at 0 if
#     shown before any Redguard world, so that pane's first sky opens one drift step before its capture frame).
#     Next: LAB_1's texture budget (owner call) and PS2 LAB_2B's scene buffer budget (measure first), the
#     environment reflection, the Xbox display gamma ramp (owner decision).
# stats/list/show also accept a classic INSTALL DIRECTORY (those games have no single plugin
#   file). Arena synthesizes ATPL (TEMPLATE.DAT strings), AINF (.INF level definitions),
#   ALOC (CITYDATA world-map locations) and APRV (provinces) — 1,186 records on a retail install.
#   ⚑ The Arena v1.07 CD IMAGE is the install too (`809dfbc1`, 2026-10-15): a classic data root may be one file read
#   as the directory it holds (Core/Vfs/ImageDataRoot: root entries = loose files, the root GLOBAL.BSA read out whole
#   and parsed in memory, ArenaBsaParser.TryParse). ArenaLevelLibrary and ClassicModelCompanions follow it, so
#   records, catalog, maps, scenes and models from the .chd equal the unpacked build's (ArenaDiscInstallRetailTests).
#   ⚠ Only the ROOT GLOBAL.BSA: DEMOS\DELTAV\GLOBAL.BSA on the CD is the Delta-V demo's, another Arena-format
#   archive. ⚠ The CD ships CITYDATA.65 and no CITYDATA.00, so neither the image nor its tree generates cities,
#   wilderness or random dungeons (its catalog's 890 entries are the MIF files with their levels and the 70 RMDs).
#   ⚠ An image data root that holds an XnGine BSA at a companion archive location (BSI.BSA, 3D.BSA, 3D.BS6,
#   ARCH3D.BSA, BLOCKS.BSA) or a root GLOBAL.BSA above 64 MiB is REFUSED by ClassicModelCompanions
#   (NotSupportedException), never left silently empty.
#   Daggerfall (pass DF\DAGGER, the dir holding ARENA2) synthesizes DREG (62 regions), DLOC
#   (15,251 MAPS.BSA locations: type, map pixel, buildings, dungeon blocks), DTXT (1,408 TEXT.RSC
#   strings with their variants), DBOK (91 books with page text), DMSH (10,251 ARCH3D meshes:
#   version, points, planes, triangles, textures, size), DBLK (1,295 BLOCKS.BSA entries: RMB
#   building/object census, RDB object-list census), DQST (234 quests: .QRC messages plus the
#   decoded .QBN: record counts, opcode census, diagnostics, References (each value the install's data names, e.g.
#   B0B71Y03's "#61 sound 19 = DAGGER.SND entry 17, 6.89 s") and the listing), DSND (459 sounds), DMUS (131 HMI
#   songs: tracks, note-ons, length, loop seconds, source name) and DVID (17 movies)
#   — 29,199 records.
#   Redguard (pass the install root) synthesizes RWLD (29 WORLD.INI worlds), RMAP (27 maps\*.RGM
#   databases: placement/static/light/flat/marker/rope/nav-graph counts, bounds, entries+exits,
#   ROB resolution) and ROBJ (1,664 script objects: label, script alias, instances, script bytes,
#   animation meshes, first placement + mesh) and RTXT (4,866 ENGLISH.RTX lines: text, voiced,
#   rate/depth/duration; the database is the one SYSTEM.INI's [system] rtx_filename names, ENGDEMO.RTX in the
#   demo, which is not yet detected as an install; `classic text <dir>` still opens ENGLISH.RTX).
#   Map identity is a NAME HASH (`ClassicNameHash`) —
#   WORLD.INI registers ISLAND three times and HIDEOUT never, so the world index cannot key a map.
#   Format spec: docs/research/redguard_rgm_format.md (every chunk tiles 27/27).
#   Battlespire (pass the install root or GAMEDATA) synthesizes BMSH (2,640 meshes: 3D.BSA minus
#   its 5 non-mesh strays, plus 245 loose .3D), BTXT (254 TXT.BSA entries) and BLVL (45 BS6 levels:
#   mesh list/placement/light/flat counts, bounds, most-placed meshes) — 2,939 records.
#   Fallout 1 AND 2 (pass the INSTALL root — assets are in the DATs, not loose) synthesize FPRO, one
#   per prototype: FO1 4,306 (242 items / 312 critters / 908 scenery / 1,176 walls / 1,622 tiles /
#   46 misc), FO2 7,650 (531/483/1,851/1,633/3,102/50). Each carries its name and description
#   resolved from the family's PRO_*.MSG, plus art
#   FID, light, flags, script, subtype and material. FormIDs need no hashing — domain 0x50 + the
#   family byte, index = the PID's own 24-bit index, unique by construction.
#   ⚠ The critter record is 412 B in FO1 and 416 (0x1A0) in FO2 — but TWO of FO2's own critters
#   are still 412, so the size is a SET, never a per-game constant. Every other size matches.
#   ⚠⚠ A prototype is addressed through its family's .LST, NEVER by file name: the PID's low 24 bits
#   are a 1-BASED LINE NUMBER there and that line names the file. `<pid>.PRO` is wrong for 1,151 of
#   the 4,306 (886 scenery alone). Resolution goes through the layered mount, so loose DATA\ shadows
#   CRITTER.DAT shadows MASTER.DAT exactly as the game resolves it.
#   ⚠ .MSG ids are NOT unique — 14 are duplicated with different text across the 27 game files, and
#   the LAST occurrence wins (PRO_SCEN 85400 "Sign" + 85401 twice settles it: only the second 85401
#   reads as Sign's description). Prototype name is text id N, description N+1.
# Fallout 1/2 SAVE.DAT (Core/Formats/Fallout/FalloutSaveFile + FalloutSaveBody)
#   One BIG-endian header serves both games; +0x18 is 0x00010001 (FO1) or 0x00010002 (FO2).
#   ⚑ TWO oracles outside the file: the real-world date at +0x5B == the file's own mtime, and the
#     IN-GAME date at +0x65 == the game's published campaign start (FO1 5 Dec 2161, FO2 25 Jul 2241).
#   ⚠⚠ The in-game date is MONTH-then-DAY, the REVERSE of the real-world date. Only the FO2 save
#     settles it (its pair is 7 and 25; 25 cannot be a month) — FO1's 12/5 works either way round.
#   The in-game clock at +0x6B is 264,861 (FO1) and 315,657 (FO2). ⚠ Both were once published 512
#     low (0x0A9D transcribed as 0x089D) and the wrong value reached a test vector. The UNIT is not
#     established; the tail records step by 10 from 6 above it.
#   ⚠⚠ THE THREE FIXED-WIDTH NAME FIELDS (player +0x1D/32, save +0x3D/30, map +0x73/16) ARE READ TO
#     THE FIRST NUL, and whether the engine PADS or TERMINATES is NOT established — the retail bytes
#     cannot say, because every byte after the terminator is zero in all three fields of BOTH saves
#     (they end at 3/4/10 and 9/9/12). First-NUL is the CONSERVATIVE choice, not a measurement: it
#     agrees with the padded reading whenever the padding is NUL and never emits junk. ⛔ Do not
#     record it as measured (the doc did, while the code did the opposite thing) — a fixture whose
#     field carries junk after its NUL is what would settle it, and a test in each game watches for
#     exactly that. Contrast FalloutMapFile's name field, which CAVES.MAP's leftovers DO settle.
#   Preview thumbnail: 224 x 133 8-bit COLOR.PAL indices at +0x83, ending 0x74E3 in both games —
#     fixed by the file, not by arithmetic: exactly 131 NULs follow, ending one byte before the
#     globals array. ⚠ FO1's last 224-byte row is not picture (its last byte is 0); FO2's is.
#   ⚑⚑ Globals at 0x7567: N big-endian int32 in VAULT13.GAM declaration order, N = the .GAM's own
#     count (618 in FO1, from MASTER.DAT — not stated in the save). 618/618 equal its initials.
#   ⚠⚠ EXACTNESS is what pins that, NOT a score: 586 of the 618 initials are ZERO and zero is
#     endian-symmetric, so BE one byte off scores 566-586/618 (measured 571/566/586/572 at
#     0x7563/0x7566/0x7568/0x756B) and a LITTLE-ENDIAN read at the right offset scores 586/618. The
#     exact 2,472-byte BE pattern occurs at 0x7567 and 0x7F23 and nowhere else; the LE pattern
#     nowhere. ⛔ Do not say "a wrong reading scores near zero" — it survived a round in the test
#     file after being banned in the production doc, which is exactly how a weaker test gets in.
#   ⚠⚠ The array is stored TWICE and a START-OF-GAME SAVE CANNOT PROVE THAT — the control is the
#     MID-GAME FO2 save, where exactly 5 of 696 globals differ from patch000's VAULT13.GAM initials
#     (GVAR_PLAYER_REPUTATION 15, GVAR_TOWN_REP_ARROYO 65, …) and the block still appears twice.
#     Between the copies: the visited-map list (a count byte then that many NUL-terminated .SAV
#     names, which ARE the sidecars on disk; exactly one hit per file). ⚠ The count's FIELD WIDTH is
#     not settled, so the reader locates the list by its names.
#   ⚑⚑ Then a u32 = the UNCOMPRESSED AUTOMAP.SAV length: FO1 2,218 (plain file), FO2 10,449 (a
#     4,160-byte gzip that inflates to 10,449). ⚠⚠ Once recorded as REFUTED because FO2's automap
#     was measured on disk WITHOUT inflating it. INFLATE BEFORE YOU MEASURE.
#   ⚑ Player stats: 35 int32 at 0x8BF8 LOCATED BY CONTENT — eleven published derivations (HP
#     15+ST+2*EN, AP 5+AG/2, AC=AG, melee ST-5, carry 25*ST+25, sequence 2*PE, healing EN/3,
#     crit=LK, DR_EMP 100, rad 2*EN, poison 5*EN). ⚠ 38,200 candidate offsets (38,339 B, a 140-byte
#     window, bound at <= len-140), of which the primaries-in-1..10 pre-filter alone leaves TWO, so
#     the eleven separate 1 from 2 on FO1; on FO2 25 pass the pre-filter and ⛔ ZERO pass the eleven
#     — FO1-only until an FO2 fixture explains it.
#   ⚠⚠ .SAV SIDECARS: FO2 GZIPS THEM, FO1 DOES NOT. Route on the 1F 8B magic
#     (FalloutSaveFile.TryReadSidecarMap), never on the game or the extension. They are ordinary
#     Fallout MAPs (version 19 / 20) whose +4 name field equals their own file name. AUTOMAP.SAV is
#     not a map in either game and is refused on its leading dword — but it follows the same
#     compression rule as the maps beside it.
#   ⚠ +0x6F (35 / 4) is UNDECODED. FO2's DATA/MAPS.TXT gives [Map 004] map_name=arvillag against
#     that save's 4 and its ARVILLAG.sav — one agreeing point, so nothing is exposed. FO1 has no
#     oracle: no MAPS.TXT in MASTER.DAT, and FALLOUTW.EXE's only table naming V13ENT is the
#     city-entrance table, whose index 35 is HOTEL.MAP.
#   ⛔ Everything else is handed back as .Body: the byte at 0x7566, +0x61, the 35 zero int32 after
#     the stat block, skills/perks/inventory/party, and 19 twenty-byte tail records from 0x8ECC
#     (time, 3, small, PID family byte 4, 0) after which the STRIDE BREAKS. ⚠ "~89 records to EOF"
#     is refuted — 62 of those 89 have a zero first word and 3 bytes are left over.
#   Fallout Tactics saves (core\user\save\*.sav) — `Core/Formats/Tactics/TacticsSaveFile`.
#   ⚑⚑ A save is NOT one mission file, it is an ARCHIVE of the game's user/$$current$$ directory:
#     a '<saveh>' v2 header (u8 flag, FIVE wide strings — speech path, title, save name, mission
#     name, in-game date — EIGHT '<zar>' slots and SIX floats; 65,019 B on the retail fixture) then
#     '<campaign_save>' v1 = u32 count + per entry (wide path, u32 length, a whole file). Snake.sav
#     tiles 273,875/273,875 with two entries: mission01.sav 104,330 and save.cam 104,378.
#   ⚑ TWO STRING ENCODINGS SHARE ONE u32 PREFIX, split by BIT 31: set = UTF-16LE code units, clear
#     = the ASCII form the <esh> property bags use — both occur in the SAME file, so read the flag,
#     never assume (0x80000000 alone is an EMPTY wide string). ⛔ "u32 1 then a lone 0x80 byte" is
#     refuted by the second <saveh> inside the archive. ⚠⚠ The SAME flag governs a world's <mph>
#     team roster: 127 of the 128 shipped missions write those names ASCII and ONE
#     (core/editor/ambientExample.mis) writes them wide, so an ASCII-only roster reader looks right
#     on the whole campaign and silently returns an EMPTY roster on that file (fixed 2026-09-07).
#   ⚠ The '<world>' container IS the mission's (size twice + zlib) but the version is 70 (shipped
#     missions are 68/69) and the payload does NOT open with '<mph>', so TacticsMissionFile.Teams is
#     EMPTY on a save world: it opens with the mission path, <sgd> v5 (72 B), the briefing, <SSG> v1
#     (20 B), <entity_file> v3 (52 class names) and a 12-byte entity-list header, first <esh> at
#     4,820. The roster comes from the world's '<Team>' v2 chunks instead
#     (TacticsMissionFile.ScanTeams — a SCAN of the undecoded entity section, run lazily): the
#     save's nine equal mission01.mis's nine by name and flag, wide in the save, ASCII in the mission.
#   ⚑⚑ A ZLIB STREAM'S END IS NOT CHECKED BY INFLATING IT. .NET's ZLibStream stops at the end of the
#     deflate data and silently ignores trailing bytes, so "the stream consumes the file exactly" is
#     NOT proved by a successful inflate that matches a declared size. The trailing big-endian u32 IS
#     the Adler-32 of the inflated data (RFC 1950), so compare it: TacticsMissionFile.TryParse does,
#     and 129/129 real worlds pass with zero unused bytes. This trap generalises to every container
#     that hands a reader a zlib payload.
#   ⚑ THE MISSION CORPUS IS 128 SHIPPED FILES: 103 inside the seven mis-*.bos / Mis-Main_0.bos
#     archives PLUS 25 LOOSE on disk (12 campaign under core/campaigns/missions/core,
#     core/editor/ambientExample.mis, 12 multiplayer under core/missions) — versions 68 x98 / 69 x30
#     (87/16 archived, 11/14 loose), so the loose files are not a version subset and "every shipped
#     mission" must include them. ⚠⚠ Windows file patterns are CASE-INSENSITIVE: enumerating
#     "mis*.bos" and then "Mis*.bos" returns the SAME seven archives, and counting that list without
#     de-duplicating is how a bogus "206 missions / 207/207" figure reached shipped source comments
#     on 2026-09-06 (2x the truth in both version terms). Count once, and say which population.
#   ⚠⚠ The briefing text is NOT byte-verbatim in loc-mis_A.bos's MIS_01_Speech.txt — the shipped
#     file wraps lines and writes paragraph breaks as literal \n escapes; only after dropping the
#     escapes and layout whitespace do the save's 1,431 non-blank characters match its MISSION_BRIEF
#     block. ⛔ Do not assert raw containment: it fails after 308 of 1,732 characters.
#   ⚑ save.cam = '<campaign>' v21 (distinct from the shipped bos.cam v19): 65x34 grid, 95 CVARs,
#     27 locations + 30 special encounters as <esh> bags, 109 '<random_force>' v2, 232 stock rows,
#     66 recruits. ⚠ 'varTableHeader' NUL '1' NUL is a BRACKETLESS tag — match it literally.

# Render commands (output: PNG sprites)
render <path> -o <dir>                     # Render single NIF to PNG
render <dir> -o <dir>                      # Batch render all NIFs in directory
render <prefix> --bsa <bsa> -o <dir>       # Batch render NIFs from BSA by prefix
render npc <meshes-bsa> --esm <e> -o <dir>  # Actor sprites, the complete actor (--head-only: the legacy head);
                                            #   auto-detects texture BSAs; --npc/--npc-file select actors
                                            #   --dmp <dump>: runtime FaceGen + weapon state
                                            #   --dmp-equip: + worn armor from runtime biped slots
                                            #   (player = --npc 0x14; any loaded actor works)
                                            #   ⚑ --gpu on Skyrim (original release), Oblivion, Fallout 3 or New Vegas is
                                            #   NATIVE capture (`941dfd028`, `184e5364e`; NpcNativeCapture12; Windows build
                                            #   only, the portable CLI throws PlatformNotSupportedException): the live
                                            #   viewer renderer, windowless, one transparent N x N PNG an actor (--size
                                            #   1..4096) in the viewer's camera, materials and lighting; NPCs of all four,
                                            #   creatures of Oblivion and New Vegas only (a batch selecting another kind is
                                            #   refused whole). ⚠ It REFUSES, never ignores, every sprite-only option
                                            #   (NpcNativeCapturePolicy), and for a creature --head-only, --no-egm and
                                            #   --no-egt. Without --gpu, or in another game, the sprite path (D3D12 when a
                                            #   device exists, else CPU). --portrait (native only; not with --head-only or
                                            #   --glb): head and shoulders 15 deg off the actor's +Y front, facing
                                            #   image-right, on the NPC Head/Neck/Spine2 rig (Skyrim) or the Bip01
                                            #   Head/Neck1/Neck/Spine2 rig (BethesdaActorPortraitPolicy); ⚠ Oblivion
                                            #   headwear joins the head by TES4 BMDT bits 0/1 (Head, Hair) only: Fallout's
                                            #   other headwear bits are TES4's weapon, back weapon, side weapon and torch
                                            #   slots. A creature or an ambiguous rig keeps the full-body frame; a Skyrim
                                            #   scene in an HKX or initial pose with no portrait bounds is refused.
                                            #   --havok-animation <hkx> --havok-skeleton <hkx> [--animation-time s]: one
                                            #   explicit original Skyrim HKX sample (virtual paths in the mesh archives,
                                            #   nothing inferred; s finite, >= 0 and inside the clip, default 0).
                                            #   --animation-step <s> (repeated; `54fd705f2`): replays the initial pose's
                                            #   authored neutral playback by those update deltas instead (each finite and
                                            #   >= 0, at most 100,000; a history reaching the first clip event refuses, and
                                            #   so does a withheld playback: no static substitute). Each needs --gpu and a
                                            #   complete original Skyrim NPC (creatures and other games refused), not with
                                            #   the other, --cpu, --head-only, --bind-pose, --anim or --glb. Without either
                                            #   a Skyrim actor stands in its initial pose (Original Skyrim actor pose, DO
                                            #   NOT RE-INVESTIGATE). --level N --seed S (`7880fc51e`; --seed needs
                                            #   --level): ONE NPC (exactly one --npc/--npc-file match, no creature) at
                                            #   player level 1..65535 (statistics not scaled) WEARS one repeatable
                                            #   generated inventory (an empty generation never falls back to the authored
                                            #   one; an incomplete one draws the known items and says why); PNG and plugin
                                            #   sources only. Oblivion NPCs: authored CNTO plus LVLI candidates, no
                                            #   statistics; an NPC COED empties the inventory as partial, and an LVLG, a
                                            #   COED or LVLF bits beyond 0/1 leave that list unrolled.
                                            #   GUI: every Explore > Data > Actors gallery tile (and Assets actor node)
                                            #   is this capture at 96 px, portrait-framed (`27d591291`); ⚠ a tile is
                                            #   stored on disk (`133499bcb`) only from the canonical profile
                                            #   (NativeActorTilePersistencePolicy) with a manifest of every mesh,
                                            #   texture and record input, each re-checked before the stored pixels are
                                            #   served, and only for a game whose compositions were reviewed as complete
                                            #   (NpcBrowserService.TileDependencyRefusal: Oblivion, Fallout 3, New Vegas
                                            #   and, since `d08aa7a76`, Skyrim, whose native full-actor tiles alone
                                            #   qualify: its CPU sprite route stays UnreviewedGame,
                                            #   SpriteTileDependencyRefusal); a memory dump never persists, and ANY
                                            #   FALLOUT_VIEWER_* environment variable, even empty, turns tile reads and
                                            #   writes off. The native tile worker waits, cancelably, for the open's one
                                            #   record-hashing pass before its first lookup
                                            #   (ActorTilePersistence.WaitForContent, `d08aa7a76`), so a new session's
                                            #   first tile is served from disk (before, it drew again while the hash was
                                            #   pending). Accepted 2026-10-29 in the GUI on Brelyna 0001C196's tile:
                                            #   stored once cold, then served in a fresh process with no native render;
                                            #   SkyrimActorTileDependencyRetailTests (Bucket B) states her cold and warm
                                            #   inputs, the hidden staff and the authored HKX included, and an override
                                            #   of either invalidates the stored tile.
                                            #   ⚑ SETTINGS > THUMBNAIL CACHE (Shared SettingsView, `4a1bfc90e`, Shared
                                            #   a4fabf5be): the page shows Appearance, Language and the shared cache
                                            #   section over ApplicationThumbnailStorage.Thumbnails, the one pixel store
                                            #   of DDS/DDX tiles, movie posters, model tiles and actor tiles (in use, a
                                            #   limit of Off or 16 MiB steps to 16 GiB, 512 MiB by default, Clear, the
                                            #   folder, Open folder; measured again each time Settings is shown). At the
                                            #   limit nothing is evicted and nothing new is saved: tiles are drawn while
                                            #   shown and drawn again when a recycled tile returns (an actor tile counts
                                            #   ActorTileRefusal.StorageFull, Off StorageOff). The actor tile manifests
                                            #   and poster descriptions are the owner's companions
                                            #   (ThumbnailCacheCompanion): Clear and Off empty them with the pixels, and
                                            #   they are not counted against the limit. The Assets filter menu's Clear
                                            #   runs the same owner Clear. ⚠ A folder whose limit is not 512 MiB (Off
                                            #   included) makes builds from before this change draw without storage
                                            #   until 512 MiB is set again. GUI acceptance is open.
render model <folder-or-archive> --asset <path.nif> -o <new.png>  # One NIF as its Explore > Assets tile draws it
                                            #   (`48d99367b`; NativeModelCaptureCommand; Windows build only: the
                                            #   portable CLI exits 2 after checking its options, before opening a file):
                                            #   a NIF MODELS tile (Gallery coverage above), with its preparation, frame
                                            #   and refusals, at --size 64..4096 (default 512): one transparent N x N
                                            #   PNG of the initial pose. The source is a loose folder (archives inside
                                            #   it stay unopened leaves) or one BSA or BA2; --asset is the exact path in
                                            #   that tree (an archive's tree starts at its top folder:
                                            #   meshes\clutter\barrelpile01.nif), either separator, case ignored; an
                                            #   absent or ambiguous path, a drive, an empty, . or .. component or a
                                            #   non-.nif name refuses, never a same-named leaf elsewhere. -o is a new
                                            #   .png, never overwritten (written beside it, then moved). ⚠ REFUSED (exit
                                            #   2): incomplete external geometry (a tile draws it partial) and every
                                            #   draw a tile refuses. --animation <path.kf> [--clip i] [--time s]
                                            #   (`79db4e8e4`): one KF of the model's family catalog, as the Assets
                                            #   preview lists it, by its virtual path or its path below the family root;
                                            #   accepted sequence i (default 0) sampled at s seconds (finite, >= 0,
                                            #   within the clip; default 0) and framed on that pose; a nonzero --clip
                                            #   needs --animation, and a KF with no accepted sequence refuses (exit 2).
                                            #   --time s (since `96a527a4e` also without --animation) is the native
                                            #   material-controller clock (UV scroll, alpha and flipbook controllers;
                                            #   with --animation the same s samples both), printed on a "Native
                                            #   material-controller time" line; a time whose controller arithmetic
                                            #   overflows is refused before capture. Prints the binding summary, then
                                            #   the source, asset, primary SHA-256 and mesh parts. Exit 0; 1 a bad
                                            #   argument, a missing asset or geometry, an existing output or a read
                                            #   failure; 2 unsupported; 130 canceled. Accepted 2026-10-27 (receipts
                                            #   under NIF MODELS): Fallout 3 barrelpile01 (exit 0) and antrefusepile05
                                            #   (exit 2), Oblivion bearbody at 512 px, and bearbody with idle.kf at 0
                                            #   and 0.5 s; the foundation (2026-10-29): Morrowind in_lava_1024 and
                                            #   act_hot_oil_512 at 0 and 0.25 s, the 0.25 s images moving (61,928 and
                                            #   61,165 pixels changed) with byte-identical time-zero controls.
render classic-world <data-root> --list [-e <filter>]   # A classic install's world catalog (id, views, kind)
render classic-world <data-root> -e <id> -o <new.png>   # Headless capture of one world's 3D view, composed and
                                            #   lowered exactly as Explore > Maps' presenter does (Windows build only,
                                            #   no window); writes <png>.capture.json beside it. --size WxH (1920x1080
                                            #   default), --pose x y z yaw pitch, --profile <game>, --faithful (point-
                                            #   sampled textures, the viewer's faithful filtering), --hide-layer <set id>
                                            #   (repeatable, e.g. scene.ceilings, as the viewer's Layers settings turn a
                                            #   set off). Exit 2 = unsupported.
                                            #   ⚑ Palette lights (`c5ccfcdfc`, Shared 31faa56d6): the capture composes
                                            #   as the presenter does, restoring each model's palette light streams
                                            #   after the source lowering (WorldScenePaletteLightStreams.Restore) and
                                            #   naming placements through WorldScenePlacementName, and draws through
                                            #   Shared's palette light route over the source's registry
                                            #   (ScenePaletteLightRouteFactory.ForDocument), as Explore > Maps'
                                            #   presenter draws EVERY source through
                                            #   ScenePaletteLightRouteFactory.Create over the pane's one
                                            #   ClassicPaletteLightRegistry (a factory set only for lit sources would
                                            #   depend on the order sources open: the presenter is built once). Arena,
                                            #   Battlespire, Redguard and Shadowkey draw programs (their lines above).
                                            #   Qualified by scoped tests, eight native capture cases and one inspected
                                            #   Azra still; full game parity, exports, GUI acceptance and paired
                                            #   native-memory acceptance are open.
                                            #   <data-root> resolves as Explore resolves the path: a directory = the
                                            #   install at or up to four levels above it; a FILE = the install around it
                                            #   first, else the file itself when it IS the install, by Explore's own
                                            #   method (AssetBrowseSession.DetectInstallFile: a JAR, then a disc image
                                            #   the one disc-install rule admits,
                                            #   ClassicSourceProbe.TryDetectDiscInstall), so the BoS PS2/Xbox
                                            #   .iso/.xiso/.chd, an Oblivion PSP UMD (.iso or .chd) and the Arena v1.07
                                            #   CD (the .chd or a 2048-byte-sector .iso) need no --profile and the
                                            #   adapter opens the image (the UMDs and the CD since 2026-10-15, measured
                                            #   from the stored CHDs: the 2007-2-1 UMD lists 72 zones and draws
                                            #   Anticlere_1 within 3 pixels, at most 3 of 255, of the extracted tree; the
                                            #   CD lists the tree's 890 entries and draws IMPERIAL.MIF byte-identically).
                                            #   ⚠ A disc image of any other game is REFUSED (usage error with the rule's
                                            #   reason; Explore opens it as a plain archive; `stats` fails with the same
                                            #   reason): its readers read directories, so pass the extracted build.
                                            #   ⚠ A .cue/.bin pair passes none of the disc probe's gates: only
                                            #   --profile Arena opens one. --profile skips detection (the named game
                                            #   opens the path as given). A disc-image capture hashes its markers
                                            #   inside the image (ClassicCaptureMarkers, `69a7c34a2`): the same
                                            #   relative paths and digests as the extracted tree.
                                            #   ⚠ The Windows exe is a GUI-subsystem app (PE subsystem 2), so PowerShell's
                                            #   `& exe ... 2>&1` neither waits nor captures: it returns at once with no
                                            #   output, $LASTEXITCODE unset, the process still running (measured
                                            #   2026-10-09). Use Start-Process -Wait -RedirectStandardOutput.
render classic-world-compare <accepted.png> <candidate.png> [--report <new.json>]  # The classic capture parity gate's
                                            #   comparer (B15; every build, no GPU): receipts must match (entry, inputs
                                            #   by SHA-256, budgets, display settings, request, adapter, lighting) or it
                                            #   REFUSES (exit 2). ⚑ Capture receipts are
                                            #   bmt-classic-world-native-capture-v2 since `c5ccfcdfc`: a paletteLight
                                            #   object (route revision, programmed materials, each environment's id,
                                            #   digest and the state the eye selects); the lighting facts are (none) for
                                            #   a v1 receipt and for a world with no program, so only a re-lit world
                                            #   refuses against a v1 baseline (category lighting) until a new baseline
                                            #   is accepted (gate entries redguard-start, arena-start, battlespire-l1
                                            #   and shadowkey-azra);
                                            #   then exact, or luma deltas within the stated tolerance (exit 0), else exit 4.
                                            #   ⚠ The control: the accepted image against its own horizontal MIRROR must
                                            #   exceed the tolerance, else nothing passes (a chirality regression must show).
                                            #   Driver: tools/scripts/Invoke-ClassicCaptureGate.ps1 (-AcceptedDirectory <set>
                                            #   -OutputDirectory <new>; without -AcceptedDirectory it captures a baseline).
                                            #   Seven entries since `69a7c34a2`: the five games, and Oblivion PSP
                                            #   Rhalta_2 (2007-1-31) from the tree and from its UMD image (entry Media;
                                            #   -DataRoot keys such an entry by its name, never by its game).
                                            #   Captures run BelowNormal at any time (OD-4, 2026-10-14). A 30 s window
                                            #   under 5% of a core with a Ready thread is STARVED (hybrid CPU: BelowNormal
                                            #   gets no CPU while the E-cores are busy): not counted against the timeout,
                                            #   and past -StarvedLimitMinutes (120) the entry is capture-starved, never
                                            #   failed as hung. Receipt bmt-classic-capture-gate-v3 (v3: each candidate's
                                            #   palette light summary; accepted sets may hold v1 or v2 capture receipts).
                                            #   Structural half: ClassicCaptureStructuralParityRetailTests (RUN_BUCKET_B=1 AND
                                            #   RUN_GPU_TESTS=1; needs the -Full build). Design: one-world viewer section 4.2.
render world-terrain <plugin> -w <world> --x X --y Y -o <new.png>  # Windowless native D3D12 terrain + materials PNG
                                            #   (`6b17b40e9`; Windows build; Oblivion, Fallout 3, NV, Skyrim):
                                            #   orthographic, neutral light, no references, dry unless --water; an LTEX
                                            #   without a selected diffuse fails, no default. --cells 1..32 (4), --size
                                            #   64..4096 (1024), --textures-archive (ordered; replaces discovery).
                                            #   --imagespace (`255e90c0e`; FO3, NV, Skyrim): none (default: the neutral
                                            #   ACES grade), automatic (the viewer's precedence for the CELL under the
                                            #   projection's focus; an unresolved parent route or a missing authored
                                            #   IMGS refuses) or one exact IMGS; one fresh adaptation, no weather or
                                            #   IMAD. --water (`91d5763e5`): the CELL water the 3D view keeps
                                            #   (WorldWaterCatalog and its spatial index over the selected cells only: a
                                            #   hidden cell's kept water frames the capture, and a region with no
                                            #   terrain but such water is captured; no halo cell adds water), materials
                                            #   from the camera cell's override, else the world's WATR, else (Fallout 3,
                                            #   New Vegas) the engine's default WATR, drawn through the viewer's
                                            #   orthographic water fallback at time zero (no perspective refraction or
                                            #   reflected scene content); prints the admitted and drawn cells, the
                                            #   resident textures, the pipeline, technique and limitation. Perspective
                                            #   and night parity are open. --hour h (`7cb7139cc`; 0 up to 24; Fallout 3
                                            #   and New Vegas only, else exit 2; `render world` takes it too): the 3D
                                            #   view's b3 atmosphere for one hour and one weather, the climate's first
                                            #   ungated default or --weather <FormID|plugin:FormID|EditorID> (needs
                                            #   --hour; a world with no climate or weather exits 1): its light
                                            #   direction, sun color, ambient and sunlight scale, HDR lane on, no
                                            #   shadows, fog, sky or placed lights; the automatic grade evaluates at the
                                            #   same hour and weather (climate-default-<h>h, -noon at 12); prints a
                                            #   Lighting: line. Without --hour the neutral constants stay byte for byte.
                                            #   Qualified by the foundation (2026-10-29): two inspected `render world
                                            #   --water --imagespace none --hour` captures of New Vegas Lake Mead
                                            #   (WastelandNV (19, 12), one cell, --weather NVWastelandClear) at 12 and
                                            #   18.5, the placement and framing unchanged and the sunlight color
                                            #   changed; both are dark, so the brightness is not established. Exit 0, 1,
                                            #   2 unsupported, 130 canceled.
render world <plugin> -w <world> --x X --y Y -o <new.png>  # The same capture plus the viewer's placed objects and
                                            #   supported actors (`8cb516243`; --meshes-archive ordered, else discovered
                                            #   beside the selected plugins). Fallout 3 and New Vegas go through a
                                            #   selected load order (the input alone without --load-order);
                                            #   PluginLoadOrder.Open refuses any other game's order (exit 2), so Skyrim
                                            #   is refused, and so is an Oblivion --load-order. ⚑ A PC Oblivion input
                                            #   without --load-order is a STANDALONE source since `c117ef2aa`: its own
                                            #   semantic parse, terrain, hidden quadrants and records kept as parsed (no
                                            #   load-order view, so no LAND inheritance is rebuilt over them), -w
                                            #   resolved in its own records, assets discovered beside it, and actors
                                            #   from its physical records (CreateStandaloneOblivionActors:
                                            #   NpcAppearanceResolver over a one-plugin order, each actor keeping its
                                            #   source path, FormID and record offset; a deleted or duplicated base, or
                                            #   one whose FormID an unrelated record also uses, gives no actor).
                                            #   Admitted only for a little-endian master with 20-byte record headers,
                                            #   TES4 flags & 0x201 = 1, exactly one 12-byte HEDR as its first subrecord,
                                            #   no MAST and a master count read as 0, else exit 2; a malformed header,
                                            #   or an appearance record (NPC_ or WEAP in the tests) whose FormID names
                                            #   an unavailable source slot, exits 1, while other records' slot outliers
                                            #   (Oblivion.esm holds REFR ones) keep their clamped identities.
                                            #   Preparation reads, indexes and hashes the whole plugin whatever the
                                            #   requested cells. Qualified by the foundation (2026-10-29): the 17
                                            #   WorldOblivionNativeSourceTests cases, the Bucket-B
                                            #   WorldOblivionNativeSourceRetailTests on the installed Oblivion.esm (ACHR
                                            #   and ACRE actors, each on its own undeleted record; Tamriel (0, 0)'s LAND
                                            #   data and hidden quadrants unchanged, its placement list holding grass)
                                            #   and one inspected 1024 x 1024 capture at Tamriel (0, 0): 2,847 placed
                                            #   draws, 0 unresolved model paths, terrain, trees, vegetation and ruins
                                            #   visible. Open: the grass material and its perspective fade, the GUI,
                                            #   full world parity and drawn Oblivion actors (the inspection names none);
                                            #   a square capture is no owner review card. Placements bucketed by world
                                            #   position, persistent and cross-cell ones included; NIF water geometry,
                                            #   weather and quest state not drawn (CELL water with --water, as above:
                                            #   blended placements split below and above it as the viewer's orthographic
                                            #   export draws them). ⚠ Fallout 3 and New Vegas stay UNQUALIFIED: none of
                                            #   the three earlier commits claims acceptance (`91d5763e5` qualified
                                            #   original Anvil terrain and water captures).

# Export commands (output: GLB/glTF models)
export nif <path> -o <dir>                  # Export NIF model to GLB with the native GlbWriter (NifGlbExportDefaults;
                                            #   the viewer's compatibility preview too). Since 2026-10-24 (`4d088fd45`) only
                                            #   Model Tools > Viewer's Export GLB asks NifGlbNormalizedAdmission: an
                                            #   Oblivion-family (above 4.2.2.0 through 20.0.0.5) little-endian static scene
                                            #   goes through the normalized shared writer (SceneGltfBuilder; it passed the S4
                                            #   corpus and Khronos gate); a skinned scene, a converted big-endian source and
                                            #   every other family fall back to the native writer.
export npc <meshes-bsa> --esm <e> -o <dir>  # Export NPC with FaceGen morphs + equipment
                                            #   (--dmp / --dmp-equip work here too)
export scripts <esm|dmp> -o <dir>           # One file per SCPT: SCTX VERBATIM (Windows-1252 bytes, no BOM/header) as <EditorID>.gek (FNV/FO3; else .txt; --ext), SCDA reconstruction as <EditorID>.decompiled.gek only when no source (--decompiled missing|all|none), provenance+SHA-256 in scripts.manifest.json; --id 0xFormID|EditorID (repeatable), -f substring, --overwrite, --build-label; exit 1 on unmatched --id or existing target. ⚠ VS Code opens .gek as UTF-8: set files.encoding windows1252 for *.gek or saving corrupts 0x92 (retail 0x001746C1)
mesh info <model> | mesh convert <model> <out>  # The shared model workflow (ModelDocument -> GLB or Blender package;
                                            #   `mesh formats` lists the readers, -e names an archive entry). Cut-2 NIF keys,
                                            #   each EXACT (version/user/BS/endian) and decoded strictly from nif.xml: K4 Skyrim LE
                                            #   20.2.0.7/12/83, K5 Skyrim SE /100, K6 Fallout 4 /130, K7 Fallout 76 /155, K8
                                            #   Morrowind NetImmerse 4.0.0.2, K9 Oblivion Gamebryo 10.x (ten keys: 10.0.1.0/0/0,
                                            #   10.0.1.2/0 BS 1 and 3, 10.1.0.101/10/4, 10.1.0.106/10/5, 10.2.0.0/10 BS 6, 7, 8,
                                            #   9 and 11), K10 Starfield 20.2.0.7/12 BS 172, 173 and 175. Engine rules are
                                            #   Assumed unless an RE doc reads them (Skyrim LE:
                                            #   docs/formats/skyrim-tesv-shader-semantics-20261012.md; Morrowind:
                                            #   docs/formats/morrowind-fixed-function-20261028.md); each game's
                                            #   board lists its open engine questions. ⚠ BS 131 and later store a uint Unknown Int
                                            #   where Process Script was (a four-string header walk misreads every Fallout 76
                                            #   file), and a BS 155 shader stores its data ONLY when its Name holds no string
                                            #   (nif.xml '!$Name'; every non-empty retail Name is a .bgsm/.bgem path, so that file
                                            #   is the only source). ⚠ 4.0.0.2 has no block-type table and no Block Size array:
                                            #   a block's size is what its nif.xml fields consume, walked from the inline type
                                            #   names; bool is 32-bit (Has fields hold pointer-like values). ⚠ 10.x (K9) has
                                            #   a type table but NO Block Size array either: the decoder measures each block
                                            #   from its nif.xml fields; below 10.2.0.0 a 4-byte word precedes every block (not
                                            #   in nif.xml; 0 in every readable retail file; recorded, never interpreted);
                                            #   10.0.1.0 has no BSStreamHeader; NiSkinData links the NiSkinPartition until
                                            #   10.1.0.0, NiSkinInstance from 10.1.0.101. ⚠ Starfield (K10) geometry is an
                                            #   EXTERNAL .mesh named by BSGeometry's LOD slot 0 ('/' read as '\', 'geometries\'
                                            #   and '.mesh' added; the lone .mesh reader decodes it); BS 170+ headers store
                                            #   Unknown Data bytes where Max Filepath was; BS 174's BSWeakReferenceNode holds 8
                                            #   bytes nif.xml does not describe (other version); materials are CE2 layered
                                            #   materials in the .cdb (no .mat file ships): one neutral placeholder per shader
                                            #   Name; skins bind by name outside the file and stay unbound.

# DMP commands
dmp to-esm <file> -o <out>      # Rebuild a loadable ESM plugin from a dump. Output is ESM-FLAGGED
                                #   (TES4 flags 0x00000001) — name it .esm, never .esp. The old
                                #   'to-esp' alias was removed 2026-08-30: it created an ESM anyway.
                                #   Planner-only since 2026-08-11: the legacy emission path and its
                                #   --planner-types opt-in are gone. Every decision is settled by
                                #   EsmPlanner before PlanWriter/PlanCellSectionBuilder emit a byte.
dmp modules <file>              # List loaded modules
dmp regions <file>              # List memory regions
dmp va2offset <file> <address>  # Convert VA to file offset
dmp hexdump <file> <address>    # Hex dump at address
dmp analyze <directory>          # Unified DMP analysis (persistent refs, map markers, runtime structs)
dmp buffers <file>              # Memory buffer analysis
dmp coverage <file>             # Runtime structure coverage analysis
dmp compare <f1> <f2>           # Cross-build HTML/JSON/CSV diff (weapons, NPCs, map markers, …)
dmp formtype-census <file>      # FormType distribution analysis
dmp game-time <file-or-dir>     # In-game date/time (game-clock GLOBs) per dump, sorted by build date
dmp rtti <file>                 # RTTI structure scanning

# Report validation commands (sanity-check generated reports)
report validate <input>                    # Check every field value against declared domains
report consistency <inputs...>             # Pairwise cross-build diff (loads ESM/DMP directly)
report consistency --from-html <compare>   #   …or reuse an existing dmp-compare HTML directory

# Dialogue commands (⚠ verify, debug and unattributed have classes but are NOT registered: DialogueCommand.Create)
dialogue stats <file>           # Dialogue parse statistics
dialogue tree <file> [-q 0xQUEST] [-l N] [-o <out>]  # Dialogue tree hierarchy
dialogue topic <file> <formid>  # One topic and its INFO lines
dialogue npc <file> [<npc>] [--list]  # Browse dialogue by NPC
dialogue player-lines <file> <npc> [-o <out>] [--include-promptless]  # Lines the player can say to an NPC
dialogue provenance <dmp> <formid> [--hex]  # Where a dump's INFO/DIAL came from (runtime struct, ESM bytes, scripts)
dialogue views <xml|DialogueViews dir|Scripts.zip> [--json]  # Creation Kit DialogueViews sidecars, never records
                                #   (bounded; --json carries each document's raw `xml`). Explore > Data's Dialogue Views
                                #   tab (its own tab after Dialogue since `3842b1a7e`, AnalysisSubTab.DialogueViews:
                                #   offered for plugins, dumps, classic installs and before a source is opened, never
                                #   for a save; the picker works without a record source and the diagram fills the tab;
                                #   before, an expander above the Dialogue tab's tree with a 340 px diagram; the tab is
                                #   not yet checked in the GUI) draws the authored layout (2026-10-24/25): colors ONLY
                                #   from explicit #AARRGGBB, ZIndex order; tables keep the authored font size, cell
                                #   alignment, caption and cell colors and styled runs (⚠ a table's font family is not
                                #   filtered); shape and link labels keep their text, bold, italic, underline, strikeout
                                #   and a family without : / \ # but no font size or alignment, and shapes and links no
                                #   pen width or dash.
dialogue audio <source> --plugin P --info 0xID --response N [--voice V] [--json] [-o <dir> [--force]]
                                #   One voice file by ORIGINAL plugin/INFO/response; -o exports it as stored. Exit 0,
                                #   3 missing, 4 ambiguous, 1 failure, 130 canceled.
dialogue audio-catalog <source> [--plugin-file P...] [--format json|csv] [-o <new>]  # Voice files x INFO, orphans
                                #   Both take Skyrim .fuz since 2026-10-24 (DialogueAudioIndex.IsAudioExtension); a FUZ
                                #   never takes a same-stem .lip: its embedded LIP owns the line.
dialogue speak <lip> (--speech-delay S | --master P...) [--time T,...] [--interval S] [-o <dir>]  # Headless speech
                                #   probe (`12466062e`; at least one of --time and --interval): one LIP (a file, or a
                                #   virtual path in --source) on the FO3/FNV preview clock (--cadence 1..1000/s,
                                #   default 60) -> speech-frames.json (stdout without -o); with face parts (--part
                                #   kind=nif, --human-parts; resolved in --meshes or --source) one CPU PNG a sample
                                #   (--size 32..4096). Exit 0, 1, 2 usage, 130. ⚠ The CPU path puts EVERY grid on that
                                #   clock (LipSpeechSchedule.Create): a Skyrim 0x0D .lip decodes but gets no TESV timing.
                                #   --gpu --npc <hex> (`228780b2c`, Windows build): ONE complete New Vegas or (since
                                #   `9d4eef496`) Fallout 3 PC actor at
                                #   ONE --time, ordered --master, a FRESH -o (speech-native.png + speech-frames.json;
                                #   parts, --meshes, --interval and --speech-delay refused), portrait-framed (no bounds
                                #   = refused, no full-body fallback), the head moving as below.
                                #   ⚑ Original Skyrim (`b4cbe9e20`): <lip> may instead be a .fuz path inside --source (a
                                #   FUZ needs --gpu and --source), exactly one cataloged sound\voice entry, read with
                                #   its own embedded LIP; every --master a Skyrim plugin, none missing; the FUZ's
                                #   plugin, INFO and response must be one winning INFO's
                                #   (ValidateOriginalSkyrimResponse), and --npc must have the FUZ's voice type and be
                                #   the INFO's speaker when it names one (ValidateOriginalSkyrimVoice); the whole grid
                                #   is checked as the dialogue pane checks it (Original Skyrim speech,
                                #   DO NOT RE-INVESTIGATE) and played on the original Skyrim clock, and no head bone
                                #   moves (the report's headTransforms applied: false). Accepted 2026-10-27 on Addvar
                                #   00013255, INFO 0003FF66 response 1 (exit 0;
                                #   TestOutput/skyrim-speech-head-tracks-20261027/parity-qualification.json).
#   ⚑ New Vegas and Fallout 3 speech HEAD MOTION (2026-10-26, `228780b2c`; Fallout 3 since `9d4eef496`; the dialogue
#   audio pane and speak --gpu): the target is BPTD 0x1D's HIGHEST slot of 0..14 with flags & 0x22 (HasIKData +
#   headtracking; the IK list is built AddHead, FNV 0x5E5320 + 0x5AE3D0, FO3 0x58ED20; an unusable winner refuses, never
#   a lower slot; until `9d4eef496` BMT took the lowest, the same part on vanilla, whose only such part is Head), its
#   BPNI IKStartNodeName found ONCE in the assembled skeleton; pitch/roll/yaw (tracks 30-32) are scaled x 2.0 before
#   interpolation (the witnessed fDialogueHead*Exaggeration:Audio DEFAULTS, profile
#   fnv-pc-1.4-witnessed-head-defaults-2.0, never an install's INI), the current values clamped to +-pi/2 (positive
#   FLT_MAX = 0), Euler-converted with half angles -yaw/2, roll/2, -pitch/2 and composed P x S on the posed model-space
#   head, never accumulated (FnvPcSpeechHeadMotion: the PC 1.4 witness traces 004D5570, 0064A100, 00A6E1F0 and 00C66320,
#   rounding not claimed bit-exact). New Vegas or Fallout 3 PC records with every master loaded and a flags-1 LIP only
#   (Fallout 3: ActorSpeechHeadTarget.ResolveFallout3Pc1704 and Fallout3.exe 1.7.0.4's witnessed defaults, Scatter
#   0x62D510, profile fo3-pc-1.7.0.4-witnessed-head-defaults-2.0, no INI override reproduced;
#   docs/formats/fallout3-identity-20261028.md); ⚠ the pane resolves the target uncaught, so a refusal fails the whole
#   speaking-actor preview (the voice still plays). Original Skyrim moves no head bone (its head tracks reach only TRI
#   morphs: Original Skyrim speech, DO NOT RE-INVESTIGATE). Bucket B: ActorSpeechHeadRetailTests (Boone 0x00092BD2).
#   Fallout 3 qualified by the foundation (2026-10-29) on two native 1920 px stills of Lucas Simms (INFO 00017659,
#   response 1) that verify the source and head binding and the requested pose; the mouth and beard, the GUI's audio
#   synchronization and out-of-range playback are open.

# LIP commands (facial animation samples; docs/formats/lip-fo3-fnv.md)
lip inspect <file.lip> [--json] [--samples]  # One bare LIP's stored weights; never retargets, aligns audio or writes
                                #   a game file (--samples implies --json). Revision 1, compressed LE: a nonzero byte is
                                #   literal, 00 + u16 LE n = n zero bytes (a run may end inside a float). Flags 0x1 =
                                #   FO3/FNV; 0x0D = ORIGINAL Skyrim since 2026-10-24 (TESV Scatter 0x004BBB20): a u32
                                #   stored phoneme count, which must be 16, follows frameCount and startingFrame. A row
                                #   is 16 phonemes + 17 modifiers float32 (132 B) at 30 Hz, timed from the first sample;
                                #   body = 8 (FO3/FNV) or 12 (Skyrim) + 132 x frames == declared size - 16. Any other
                                #   revision or flags, a nonfinite weight or trailing bytes: exit 1. Bounds 5 MiB
                                #   encoded, 64 MiB expanded. ⚠ A Skyrim line is a .fuz ("FUZE", u32 version 1, u32 LIP
                                #   length L, 0 allowed, L LIP bytes, then a RIFF, XWMA in every retail member, whose
                                #   size ends exactly at EOF and which is never located by searching for "RIFF";
                                #   FuzReader, 150,830 LE + SE members, 16 MiB cap): no CLI splits one (the GUI's Inspect
                                #   LIP reads the embedded LIP). Gates: FuzReaderRetailTests (Bucket B; 0x0D witness
                                #   dgintimidatequest__0003ff66_1.fuz: 136 rows, start -4, declared 17,980) and
                                #   LipCorpusTests (Bucket B plus BMT_LIP_CORPUS_ROOT and BMT_LIP_CORPUS_MANIFESTS, else
                                #   skipped). Special Edition's LIP profile is not established.

# Save game commands
save decode <file>              # Decode Xbox 360 save game file
save report <file>              # Generate save game analysis report

# Version tracking commands
version-track inventory [--builds <dir>] [--dumps <dir>]  # Build timeline w/ PE-timestamp dates
                                                          #   (defaults: Sample/Full_360_Builds, Sample/MemoryDumps)
version-track extract <file>    # Full snapshot of one ESM/DMP (slow: scans textures/geometry/runtime)
version-track report            # Cross-build comparison report
```

### EsmAnalyzer Commands (niche debugging)

```bash
# Run EsmAnalyzer (fast build, niche commands)
dotnet run --project tools/EsmAnalyzer -c Release -- <command> <args>

# Structure analysis
grups <file>                    # GRUP structure, nesting, duplicates
toft <file>                     # Xbox 360 TOFT streaming cache

# Land/export
land-summary <file>             # LAND subrecord summary
export-land <file>              # Export LAND as images/JSON
worldmap <file>                 # Generate worldspace heightmap

# Comparison
compare land <f1> <f2>          # Compare land records
compare cells <f1> <f2>         # Compare cell records
compare heightmaps <f1> <f2>    # Compare heightmap data

# Search/validate
search text <file> <pattern>    # ASCII text search
search hex <file> <offset>      # Hex dump at offset
search locate <file> <offset>   # Locate record at offset
validate structure <file>       # Validate record structure
validate deep <file>            # Deep record validation

# DMP (niche — scripts, rendering, module extraction)
dmp scripts list <file>         # List scripts in DMP
dmp scripts show <file> <id>    # Show script details
dmp scripts compare <file>      # Compare SCTX vs SCDA
dmp scripts crossrefs <file>    # Cross-reference chain diagnostics
dmp render-map <directory>      # Render map marker overlay PNGs
dmp extract-module <file>       # Extract game exe for Ghidra

# Other niche
gen-facegen <ctl-file>          # Generate C# code from si.ctl
worldmap-diag <file>            # World map category diagnostics
category-audit <file>           # Map category audit
orphan-refs <file>              # Find orphaned FormID references
```

### Semantic Diff (semdiff) - Primary debugging tool

```bash
# Compare specific FormID between converted and PC reference
dotnet run --project src/BethesdaMultitool -f net10.0 -- esm semdiff <converted.esm> <pc_reference.esm> -f 0x0017B37C

# Compare all records of a type
dotnet run --project src/BethesdaMultitool -f net10.0 -- esm semdiff <converted.esm> <pc_reference.esm> -t PROJ --limit 50

# Show all fields, not just differences
dotnet run --project src/BethesdaMultitool -f net10.0 -- esm semdiff <file1> <file2> -f 0x12345678 --all
```

## Tool Projects

| Tool                                      | Purpose                                                                                                                                                                          | Run command                                                                                      |
| ----------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------ |
| EsmAnalyzer                               | Niche ESM/DMP debugging (~60 commands)                                                                                                                                           | `dotnet run --project tools/EsmAnalyzer -c Release -- <cmd>`                                     |
| NifAnalyzer                               | NIF structure analysis (blocks, geometry, skin, havok)                                                                                                                           | `dotnet run --project tools/NifAnalyzer -f net10.0 -- <cmd>`                                     |
| PdbAnalyzer                               | PDB symbol extraction, struct layout generation                                                                                                                                  | `dotnet run --project tools/PdbAnalyzer -- <cmd>`                                                |
| RttiScanner                               | RTTI + operator new extraction from raw binaries                                                                                                                                 | `dotnet run --project tools/RttiScanner -- <cmd>`                                                |
| EgtAnalyzer                               | FaceGen EGT texture analysis                                                                                                                                                     | `dotnet run --project tools/EgtAnalyzer -- <cmd>`                                                |
| TextureAnalyzer                           | DDX/DDS texture analysis and conversion                                                                                                                                          | `dotnet run --project tools/TextureAnalyzer -- <cmd>`                                            |
| SignatureScanner                          | File signature matching in memory dumps                                                                                                                                          | `dotnet run --project tools/SignatureScanner -- <cmd>`                                           |
| TerrainAnalyzer                           | Heightmap/terrain analysis                                                                                                                                                       | `dotnet run --project tools/TerrainAnalyzer -- <cmd>`                                            |
| EsmSchemaGen                              | Generate per-game C# record schemas from xEdit wbDefinitions                                                                                                                     | `dotnet run --project tools/EsmSchemaGen -- <cmd>`                                               |
| CorpusTool (sibling repo `..\CorpusTool`) | Build `Sample/Builds` + `../Media` from `../CorpusTool/profiles/BethesdaMultitool.json`; one exe shared with NeversoftMultitool and AweMultitool (see "Regenerating the corpus") | `../CorpusTool/bin/CorpusTool.exe verify --config ../CorpusTool/profiles/BethesdaMultitool.json` |
| ShaderProbe                               | Extract/probe FNV shaderpackage.sdp for renderer parity                                                                                                                          | `dotnet run --project tools/ShaderProbe -- <cmd>`                                                |

## Key Source Directories

```
src/BethesdaMultitool/
├── CLI/
│   ├── Commands/
│   │   ├── Analysis/       # search, stats, list, show, diff, compare, world, analyze
│   │   ├── Esm/            # esm convert/stats/dump/diff(5 variants)/semdiff/cell
│   │   ├── Bsa/            # bsa list/extract/convert/find/validate/debug
│   │   ├── Dmp/            # dmp modules/regions/buffers/coverage/compare/rtti/formtype-census
│   │   ├── Dialogue/       # dialogue stats/tree/topic/npc/player-lines/provenance/views/audio/audio-catalog/speak
│   │   ├── Export/         # export nif/npc (GLB model export)
│   │   ├── Save/           # save decode/report
│   │   └── Version/        # version extract/inventory/report/track
│   ├── Rendering/          # Pipeline implementations for render/export commands
│   │   ├── Nif/            # NifExportPipeline.cs (NIF→PNG/GLB)
│   │   ├── Npc/            # NpcRenderPipeline.cs + NpcExportPipeline.cs (head+body+equipment), NpcNativeCapture12.cs (--gpu)
│   │   └── Gltf/           # GLB validation
│   ├── Formatters/         # Semdiff formatting, diff resolution
│   ├── Show/               # Record display renderers (Actor, Item, Quest, Misc, Generic, Magic, WorldObject)
│   └── Shared/             # CLI helpers, progress bars, table builders
├── Core/
│   ├── Semantic/           # SemanticFileLoader (format-agnostic ESM/DMP/ESP loading)
│   ├── Formats/
│   │   ├── Esm/            # ESM parsing, conversion, runtime reading, export
│   │   │   ├── Conversion/ # Xbox→PC converter engine (see ESM Conversion section)
│   │   │   ├── Runtime/    # PDB-based DMP struct readers (Readers/Generic/ + 24 specialized)
│   │   │   ├── Export/     # CSV, GECK reports, cross-dump comparison
│   │   │   ├── Parsing/    # ESM record/subrecord parsing
│   │   │   ├── Analysis/   # Semantic analysis
│   │   │   ├── FaceGen/    # FaceGen coefficient handling
│   │   │   ├── Script/     # Script bytecode parsing
│   │   │   ├── Records/    # Per-record-type models (split from Models/)
│   │   │   ├── Subrecords/ # Per-subrecord parsers
│   │   │   ├── Presentation/ # Display/formatting helpers
│   │   │   ├── Enums/      # ESM enum definitions
│   │   │   └── Models/     # Shared record data models
│   │   ├── Nif/            # NIF mesh format
│   │   │   ├── Rendering/  # Rasterizer, FaceGen morpher, GPU sprites, NPC assembly
│   │   │   │   └── Npc/Composition/  # NPC + Creature render/export composition planners
│   │   │   ├── Skinning/   # Skin data/partition parsing + LBS/DQS
│   │   │   ├── Geometry/   # Packed geometry, topology
│   │   │   ├── Conversion/ # NIF endian conversion
│   │   │   └── Schema/     # NIF format schema (nif.xml)
│   │   ├── Havok/          # HKX: Havok 2010.2 32-bit LE packfiles only (original Skyrim clips, skeletons, behavior graphs)
│   │   ├── SaveGame/       # Changed form decoder (ACHR, ACRE, REFR, QUEST, etc.)
│   │   ├── Travels/        # TES Travels mobile: Stormhold/, Dawnstar/, OblivionMobile/,
│   │   │                   #   Shadowkey/, OblivionPsp/ (J2ME is BIG-endian, Shadowkey LITTLE)
│   │   ├── Zip/            # PkZipParser — plain PKZIP for the J2ME JARs and Tactics .bos
│   │   ├── Bsa/            # BSA archive parsing + extraction
│   │   └── ...             # Dds, Ddx, Bik, Lip, Xma, Xdbf, Png, Subtitles
│   ├── Minidump/           # DMP parser, RTTI reader, FormType census, module extraction
│   ├── RuntimeBuffer/      # Runtime string extraction, pointer analysis, ownership
│   ├── Pdb/                # PDB global resolver
│   ├── Carving/            # Memory carver (file signature extraction)
│   ├── Coverage/           # DMP structure coverage analysis
│   ├── Repack/             # Xbox 360 New Vegas install to PC repacker (`repack <source> <output>`, Repacker tab)
│   └── Utils/              # General utilities
└── App/                    # WinUI 3 GUI (net10.0-windows TFM only)
    ├── Controls/           # XAML user controls (WorldMapControl, etc.)
    ├── Tabs/               # GUI tabs (SingleFileTab, BatchModeTab)
    ├── Helpers/            # EsmBrowserTreeBuilder, EsmPropertyFormatter
    └── HexViewer/          # Virtual-scrolling hex editor

src/BethesdaMultitool/Core/Formats/Esm/Conversion/
├── EsmConverter.cs                     # Main conversion orchestrator
├── EsmConverterConstants.cs            # Conversion constants
├── EsmEndianHelpers.cs                 # Endian swap utilities
├── EsmHelpers.cs                       # Compression, general utilities
├── Indexing/
│   ├── EsmConversionIndexBuilder.cs    # Pre-scan index for merging
│   └── EsmConversionStats.cs           # Conversion statistics
├── Processing/
│   ├── EsmGrupWriter.cs               # GRUP record writing
│   ├── EsmInfoMerger.cs               # Split INFO record merging
│   ├── EsmRecordWriter.cs             # Record writing
│   ├── EsmSubrecordConverter.cs        # Subrecord byte-swapping
│   └── EsmSubrecordConverter.Helpers.cs
└── Schema/
    ├── SubrecordSchemaRegistry.cs      # Field type definitions (+ partial files)
    ├── SubrecordSchema.cs              # Schema structures
    ├── SubrecordSchemaProcessor.cs     # Schema application logic
    └── SubrecordFieldType.cs           # Field type enum

tools/EsmAnalyzer/                      # Niche debugging commands (fast build)
├── Commands/                           # ~56 command files
└── GlobalUsings.cs                     # References main project namespaces
```

## Xbox 360 ESM Conversion

### Hybrid Endianness

Xbox 360 ESM uses mixed endianness:

- Record/subrecord headers: Big-endian
- Most data: Big-endian (FormIDs, floats, integers)
- Some fields: Already little-endian (e.g., INDX quest stage indices)

The `SubrecordSchemaRegistry` defines field types:

- `UInt16` / `UInt32` / `Float` - Big-endian, byte-swapped
- `UInt16LittleEndian` / `FormIdLittleEndian` - Preserved as-is

⚑ Since 2026-10-22 the decode-time overlay is GAME-SCOPED (`SubrecordSchemaRegistry.GetFixedLeLayout(game, ...)`,
which the records view's `SchemaRecordDecoder` asks for every big-endian subrecord): Fallout 3 and New Vegas read
these registrations (measured against both PC twins: no field they mark reads big-endian), Skyrim reads only
`SkyrimFixedLeFields` (ADDN DNAM +2 Flags 89/89, BPTD BPND +68/+72 impact data sets 12/12, WEAP DNAM +12 Flags
1,377/1,377), every other game none; a record with no game (`BethesdaGame.Unknown`) takes New Vegas's overlay
(Assumed: every production decoder passes the record's game, and a crash dump is pinned to New Vegas). ⛔ On Skyrim
the New Vegas offsets read WEAP DNAM's On Hit (+36) and CRDT's Effect (+12) little-endian and byte-swapped the weapon
Flags. Skyrim's other little-endian CANDIDATES (the RE census lists ARMA DNAM, BODT, VMAD, ...) are unmeasured (Open)
and wait for the Skyrim converter.

Alternate textures (MODS, MO2S..MO5S, DMDS) on all three Xbox 360 masters: the COUNT follows the record (big-endian)
and every entry field (name length, TXST FormID, 3D index) stays LITTLE-endian. Only that reading tiles: Skyrim
2,492/2,492, New Vegas 532/532, Fallout 3 328/328 subrecords (all big-endian or all little-endian: 0). Fallout 3 and
New Vegas store many lists REVERSED against PC (140 and 300; Skyrim none); `AlternateTextureParser` keeps the stored
order, the converter swaps only the count. The harvest (records view, world view) went from 0 to 1,651 / 322 / 149
base records.

### Platform-Specific Subrecords

- **PNAM** in INFO records: Present on Xbox, stripped during conversion

### Known Content Differences (NOT conversion bugs)

Many records differ between Xbox and PC due to genuine content differences, not conversion issues:

- **LSCR LNAM order**: the Xbox master lists a load screen's LNAM (location) subrecords in the opposite order to PC (2 retail records affected; every other LSCR byte-identical after conversion) — an unordered list, genuine content, not a converter bug (measured 2026-09-02 three-way)
- **LVLO padding bytes**: Xbox has `FA 06`, PC has `15 06` - both are valid, semantically equivalent
- **AIDT unused bytes**: Xbox has zeros, PC has non-zero values - likely PC-only data
- **Various counts**: Xbox has more/fewer records in some categories (REFR +2369, etc.)

When debugging, focus on fields showing **DIFF** in semantic comparison, not just byte differences in padding.

## Standard File Paths

### Sample Directory Layout

⚠⚠ **RESTRUCTURED 2026-09-07.** `Sample/Full_Builds/` is GONE — every build moved into
`Sample/Builds/` under a computed name, and the non-build fixtures were regrouped. Notes written
before that date use the old paths.

⚑⚑ **GENERATOR RELOCATED 2026-09-09.** The corpus is defined by `../CorpusTool/profiles/BethesdaMultitool.json` (private, git-ignored)
and built by **CorpusTool**, a sibling repo at `..\CorpusTool` shared with NeversoftMultitool and
AweMultitool. The in-repo `tools/corpus/SampleGenerator` was deleted that day (`git log --
tools/corpus/SampleGenerator` has its history). See "Regenerating the corpus" below.

Original media lives in the shared sibling `../Media/<build>/` (since 2026-09-13);
extracted builds stay in `Sample/Builds/`. `mediaPeers` identifies the other projects
sharing Media. `claimed` reserves `Media/New` for intake, `Media/Reference` for supporting
material, and `Media/Preservation` for packages outside the active build corpus.

```
Sample/
├── Builds/                 # THE CORPUS: game files only. 55 builds / 137.5 GB, nothing else
│   └── Game Name (yyyy-M-d, Platform - Kind)/
├── ReverseEngineering/     # binaries staged for Ghidra: X360 + Fallout 3 exes copied from their builds,
│                           #   Geck.exe a fixture from ../Media/Reference (the LAA exe and the DRM-free
│                           #   runtime dump were removed 2026-09-25; NvseFaceGenProbe re-dumps the latter)
├── Catalog/                # CorpusTool output, kept OUT of Builds/ (+ steam_depot_keys.txt, never checked in)
│   ├── catalog.json/.md    # census + the deliberate-exclusion list
│   └── builds/<name>.json  # per build: sources, date provenance, notes, each media item's CHD SHA1
├── MemoryDumps/            # Xbox 360 crash dumps          (was MemoryDump/) — a CorpusTool `fixtures` tree:
│                           #   regenerated as-is from its retained archive under ../Media/Reference
├── DebugSymbols/           # symbol file + the executable it maps onto; every folder is recreated by CorpusTool
│   ├── <build name>/                                       per-build copy rule (not the three X360 prototypes)
│   ├── Fallout - New Vegas (X360)/<date> <config>/         11 sets from the X360 prototypes (was PDB/)
│   ├── Fallout 4 (PC)/                                     fixture from ../Media/Reference (was Sample/Fallout 4/)
│   ├── The Elder Scrolls IV - Oblivion Remastered (PC)/    fixture (was Sample/Oblivion Remastered/)
│   └── The Elder Scrolls V - Skyrim (PC)/                  fixture (was Sample/Skyrim/)
├── Textures/               # an extracted copy no test reads since 2026-10-14 (deleting it is the owner's call)
├── Reference_Code/         # Source code from useful projects
├── Saves/                  # Save game files from 360 prototypes (for save decode testing)
├── TCRF/                   # Reference documentation for article writing
└── Unpacked_Builds/        # extracted July 2010 and PC trees; no test reads them since 2026-10-14
    ├── 360_July_Unpacked/
    └── PC_Final_Unpacked/
```

⛔ **Tests read the BUILDS, never extracted trees** (owner ruling 2026-10-14). `Sample/ESM` and `Sample/Meshes` are
gone; their masters were byte-identical to the build masters (360_final = the X360 Final and August prototype
`Data/FalloutNV.esm`, md5 2e80a50a...; pc_final = the 2022 Steam build's, md5 fd13cc17...; 360_proto was, by
inference, the July 2010 prototype's).

⚠⚠ **A build directory holds the unpacked game tree and nothing else.** Disc images, floppy
images and release packages are expanded into the build and then moved to `../Media/<build>/`;
symbols and executables are COPIED (originals stay) to `Sample/DebugSymbols/<build>/`; the
CorpusTool's manifests live in `Sample/Catalog/`. BethesdaAudioTranscriber's `.fnvtranscript.json` /
`.fnvreview.json` for a Data directory inside a build live under `Sample/Transcripts/<build>/<same
relative path>/`, never beside the BSAs (`Core/Utils/TranscriptSidecarStore`; the same mapping is in
`tools/scripts/transcript_typo_check.py`). They are irreplaceable work, and a regenerated build
leaves them untouched there.

⚑⚑ **Regenerating the corpus — CorpusTool, since 2026-09-09.** One exe, one JSON per repo. The exe is
`dotnet publish -c Release --no-build -o bin` of the sibling `..\CorpusTool` repo (build it there with
`pwsh -NoProfile -File tools/scripts/build.ps1`, no build arguments); the config is this repo's
`../CorpusTool/profiles/BethesdaMultitool.json` (private, git-ignored). Run from the repo root:

```bash
../CorpusTool/bin/CorpusTool.exe verify       --config ../CorpusTool/profiles/BethesdaMultitool.json   # read-only: config, unclaimed dirs, pinned CHD SHA1s
../CorpusTool/bin/CorpusTool.exe plan         --config ../CorpusTool/profiles/BethesdaMultitool.json   # what generate would do (read-only)
../CorpusTool/bin/CorpusTool.exe generate     --config ../CorpusTool/profiles/BethesdaMultitool.json [--build <substr>] [--repopulate] [--catalog-only]
../CorpusTool/bin/CorpusTool.exe import       --config ../CorpusTool/profiles/BethesdaMultitool.json   # generate, absent builds only
../CorpusTool/bin/CorpusTool.exe measure      --config ../CorpusTool/profiles/BethesdaMultitool.json [--update-config]   # disc descriptor dates, UTC
../CorpusTool/bin/CorpusTool.exe media-verify --config ../CorpusTool/profiles/BethesdaMultitool.json [--deep]
```

- `corpus.json` is camelCase, comment-free and STRICT (an unknown member is a load error). Every
  build declares its `sources` (a Steam install, a staged tree, or a disc image found under
  `search.media`), its `media` (declared per file, never sniffed: `format`, `extract`, `store`,
  `expectedSha1`) and its `date` + `dateSource` + `dateEvidence`. `verify` must report 0 problems
  before `generate` runs (`--allow-unclaimed` overrides, logged); `verify`/`plan` write nothing.
- **Dates are the disc's own, in UTC** (user ruling 2026-09-09). `measure` reads the ISO 9660 PVD,
  UDF PVD or XDVDFS FILETIME straight out of the stored CHD (`chdman extractraw`); `--update-config`
  rewrites `date`/`dateEvidence` and records the old name under `previousNames`, and the next
  `generate` renames Builds/, Media/, the DebugSymbols side tree and the manifest. Refused as junk:
  year 0000, a date more than three years in the future (remaster), one stamp shared by two builds of
  a title (stale mastering stamp — date such a disc `directoryRecord` from its executable's record,
  which `measure` cannot read yet); years 1900-1920 are read +100.
- **Optical media is stored as CHD** (`chdman` as a separate process — MAME's licence never touches
  the code): `createcd` for CD formats, `createdvd` for DVD/BD/UMD/XGD. The original is deleted only
  after `chdman verify` passes and the SHA1 is in the manifest; an existing `.chd` is never
  overwritten; a stored CHD is materialised into the research cache
  (`%LOCALAPPDATA%\Temp\CorpusTool\BethesdaMultitool`) only when its build is (re)populated.
- Format-specific extraction is delegated through `extractors`: `sevenZip` (builtin) and `repoCli` =
  this repo's own `BethesdaMultitool.exe archive extract` (raw 2352 CDs, InstallShield CAB, the Steam
  `.sim` — depot keys reach it through `BETHESDA_STEAM_DEPOT_KEYS` = `Sample/Catalog/steam_depot_keys.txt`,
  never checked in). ⚠ XDVDFS never goes through 7z (wrong partition, exit 0): the validator refuses it.
- `copyRules` COPY symbols/executables to `Sample/DebugSymbols/<build>/` (the three X360 prototypes
  instead into `DebugSymbols/Fallout - New Vegas (X360)/<date> <config>/`) and the X360 and Fallout 3
  RE binaries from their builds to `Sample/ReverseEngineering/`; `fixtures` extract the non-build
  trees (memory dumps, the PC symbol folders, the GECK) from compressed archives in `../Media/Reference`,
  so every file in a tool folder has a Media backup; `auditRules` mark a build `Modified` on a loader
  marker or root-only `ddraw.dll` that is not in its `shippedExtras`.
- Safety: nothing under `Sample/Builds` is deleted except `--repopulate` of a build whose sources all
  resolve; relocation into `../Media` refuses an existing destination; a same-name file already
  there is a duplicate only when size AND SHA-1 match.
- ⚠⚠ `corpus.json` and `tests/…/Helpers/SampleCorpus.cs` are the files that DEFINE the build names —
  exclude both from any repo-wide path sweep (the old C# catalog was corrupted three times that way).
- **Stored media is read NATIVELY**: `.chd` opens through `ArchiveReader` like any other image (see the `archive`
  section), so nothing needs chdman at run time. `RealAssetPaths.DiscMedia(build, image)` returns the raw image
  when one is still staged, else the `.chd` beside it. ⚠ Open the `.chd` DIRECTLY rather than materialising it:
  `chdman extractcd` writes ONE `.bin` for the whole disc and a single-file cue contributes one track region, so
  a redump's Redbook tracks vanish (measured 2026-09-09: 0 instead of 6 and 7). `ChdFixture`
  (`tests/…/Helpers/`) still exists to materialise a CHD with chdman for a test that genuinely needs a file on
  disk; it caches into the research directory CorpusTool uses, `%LOCALAPPDATA%\Temp\CorpusTool\BethesdaMultitool\media\<build>\`.
  The six PSP betas resolve one build each through `RealAssetPaths.Travels.OblivionPspBuild("2006-6-9")` /
  `OblivionPspBuilds()`; the old single root and the fan repack ("Modified …") are gone, and so are the two
  tests that existed only for the repack.

⚠⚠ **Media is DECLARED per file in `corpus.json`, never detected by extension.** An extension sweep
would gut three builds: the Battlespire and Redguard Steam installs each ship a raw-sector `.bin`
CD image that DOSBox mounts (484 MB / 709 MB, both passing a sync-pattern test), and Daggerfall's
hundreds of `.IMG` files are its TEXTURE format. The only genuine disk-image set is Arena's eight
`.ima` floppies.

⚑ **A container is unpacked; a game asset is not.** An installer `.CAB` holds the game's assets, so
it is expanded (Redguard's `DATA1.CAB` → `Disc 1 (Install)/extracted/`, cabinet left in place). A
`.BSA`/`.BA2`/`.DAT` IS a game asset the engine reads, so it stays packed — 72 GB across the corpus,
and `Sample/Unpacked_Builds/` already holds loose trees for the two builds that need them.

⚠⚠ **7z reads the Xbox 360 XGD image as `Udf` and returns the WRONG partition** — 13 files / 90 MB
instead of the game partition at `0xFD90000`. It succeeds while being wrong, so both XGD images are
declared `extract: keepPacked` in `corpus.json`, and the validator refuses XDVDFS through 7z. ⚠ 7z also exits 2 ("Headers Error") on the PS3 UDF Blu-ray while extracting every
file, so success there is judged by comparing the extracted count against the listing.

⚠⚠ **`Steam` and `PC` are DIFFERENT platforms here.** A Steam install is not a dated release — it
is whatever the depot last shipped, and it changes under you (Skyrim Special Edition was patched
2026-08-31; the four classic re-releases were repackaged the same day). So a Steam build is dated
from Steam's own `appmanifest_*.acf` `LastUpdated`, with `buildid` in its manifest, and the
CorpusTool re-reads both every run and reports drift. Retail media keeps `PC`.
⚠ An executable's COFF stamp is when it was COMPILED, not what shipped beside it — Oblivion stamps
2007-04-16 against a 2022-06-18 depot. ⚠ More than one appmanifest can name one install directory
(this machine has both `Fallout New Vegas` and `fallout new vegas`), so the LATEST wins.

⚑ **No build carries a user modification** (verified 2026-09-07 after fresh redownloads). Two
Steam releases BUNDLE extras and `Catalog/catalog.md` reports those separately: Fallout and
Fallout 2 ship a root `ddraw.dll` DirectDraw wrapper, Fallout 2 also `sfall-readme.txt`. ⚑ Proven
shipped, not user-added: a completely fresh redownload still carried them at identical buildids.
That is why the **original Interplay CDs are separate builds** — they are the only true vanilla
reference for the isometric Fallouts.

⛔ **Two mod markers that CANNOT discriminate, both learned the hard way:**

- The **LAA bit** — every 64-bit exe sets it and some 32-bit builds ship it (Fallout 3's 2021
  repack, Skyrim 1.9). Flagging it marked three vanilla builds. Recorded, never treated as a mod.
  It only settled New Vegas as a direct A/B against that title's own clean install (0x0122/0x0102).
- **`ddraw.dll` by name** — the 1997/1998 Interplay CDs ship the bundled DirectX 3/5 redistributable
  at `DIRECTX3\DIRECTX\DDRAW.DLL` (161,280 / 270,848 B), a different file from the Steam game-root
  wrapper (90,112 / 393,216 B). ⚑ The discriminator is LOCATION: root-only, not a tree search.

⚑ New Vegas was re-sourced from Steam 2026-09-07 after the staged copy was found carrying xNVSE and
an LAA-patched exe while its ESM and BSAs were already byte-identical to vanilla — the kind of
difference that invalidates a parity measurement while every data file checks out.

⚑⚑ **The New Vegas PC retail DVD is a STEAM retail disc, and its payload DECRYPTS** (solved
2026-09-08 — earlier notes calling it unopenable are superseded). It ships `SteamService.exe`,
`SteamInstall_English.msi` and a `.sis` naming appID 22380 + its depots; the five `.sid` files
(6.38 GB) are AES-256-CBC Steam depot data. All **431 files extract exactly**, giving the only
true October-2010 **1.0** tree in the corpus — `Data/FalloutNV.esm` at 245,491,701 B and a
`FalloutNV.exe` (16,397,640 B, COFF 2010-09-16) that exists on **no** Steam depot. Platform token
is `Steam Disc`, not `PC`. Reader: `Core/Formats/Steam/` (see the `archive` section above).
⚠⚠ **The build directory is the unpacked DISC plus the decrypted depot** (user ruling 2026-09-08): `Setup.exe`,
`resources/`, the `.sis`, the `.sim` and the five `.sid` at the build root, and `FalloutNV/` beside them holding
the 431 files decrypted out of the `.sid`s. `../Media/<build>/` holds the disc image alone (as CHD). No
duplication: nothing under `FalloutNV/` is repeated at the root.
⚠ Extraction needs the per-depot **legacy 16-byte** key, read from `depot_keys.txt` beside the
`.sim` and deliberately NOT compiled into this repo. Listing needs no key at all.

⚠ **Fallout Tactics Disc 3 is `MODE2/2352`** while discs 1 and 2 are `MODE1/2352` — its ISO 9660
descriptor is at sector offset **+24, not +16**, and a MODE1 reader reports "no CD001" as if the
disc were corrupt.

Build naming is `Game Name (yyyy-M-d, Platform - Kind)`, matching the sibling NeversoftMultitool
corpus; a build with no defensible date drops it (`Game Name (Platform - Kind)`). ⚠ **Dates are
MEASURED** — ISO 9660 volume descriptors, COFF header timestamps, or the leak's own label — and each
`build.json` says which. One measurement is JUNK and is not used: `Morrowind.exe` stamps
`2030-10-02`, so that entry falls back to the documented release date and says so. ⛔ The Brotherhood of
Steel Xbox disc's XDVDFS descriptor was recorded as reading `1601-01-03`; that was a read at the XGD1
base of an image that is a TRIMMED base-0 game partition, whose descriptor at `0x10000` reads
**2003-10-04 02:35 UTC** (measured 2026-09-08) — the build is now named from it. A self-test rejects any catalog date
outside 1993-2027.

⚑ **The three New Vegas retail discs are dated from their own descriptors** (measured 2026-09-08 off the CHDs
with `chdman extractraw -isb <offset> -ib 2048`): X360 XGD2 = XDVDFS FILETIME at `0x0FD90000 + 0x10000 + 0x1C`
→ **2010-08-22** (the video partition's PVD says 2009-10-29 and is Microsoft's, not the game's); PS3 = UDF PVD at
sector 32 and the ISO 9660 bridge PVD at 0x8000, both **2010-09-05**; the Steam Disc PVD = 2010-09-16, agreeing
with `FalloutNV.exe`'s COFF stamp. ⛔ The X360 and PS3 builds were named from the 2010-10-19 release date until
2026-09-08 because the old generator had no XDVDFS/UDF reader.

⚠ PC titles after Skyrim Special Edition are DELIBERATELY excluded (Fallout 4, Fallout 76,
Starfield, Oblivion Remastered — 403 GB). They stay installed and resolve through the test suite's
Steam probes. The exclusion is listed in `catalog.md`, not silently absent, and `catalog.json`
`Excluded[].InstallPath` records each live install (found through its Steam app id's appmanifest)
with its depot build, as it does for the Steam Arena install the Arena CD build stands for.

⚑ Tests still written against `Sample/Full_Builds/…` keep working: `SampleCorpus` (in
`tests/…/Helpers/`) reads the `LegacySources` recorded in `Catalog/catalog.json` and rewrites the
old path onto its new home, so the rename table is never duplicated. Prefer the new path in new
code. ⚠ The rewrite maps onto `Sample/Builds/` only — a legacy path naming original media (a JAR,
a disc image) now lives under `../Media/`, and `RealAssetPaths` names those directly.

### Full Game Builds (for rendering — needs BSAs + textures)

- **Xbox 360 final**: `Sample/Builds/Fallout - New Vegas (2010-8-22, X360 - Final)/Data/`
  (the build is the game partition's tree — `default.xex`, `Data/`, `nxeart`, `AvatarAssetPack`; the XGD2
  image is `../Media/<build>/Fallout - New Vegas (USA, Europe).chd`, declared `keepPacked`)
- **Xbox 360 Aug 2010**: `Sample/Builds/Fallout - New Vegas (2010-8-22, X360 - Prototype)/Diskuild_1.0.0.252/Data/`
- **Xbox 360 July 2010**: `Sample/Builds/Fallout - New Vegas (2010-7-21, X360 - Prototype)/FalloutNV/Data/`
- **PC final**: `Sample/Builds/Fallout - New Vegas (2022-5-24, Steam - Final)/Data/` (patch 1.4)
- **PC retail DVD**: `Sample/Builds/Fallout - New Vegas (2010-9-16, Steam Disc - Final)/` — the unpacked disc
  plus `FalloutNV/` (the 431 files decrypted from the `.sid`s); the image is the CHD under `../Media/<build>/`
- **PC install**: `E:\SteamLibrary\SteamApps\common\Fallout New Vegas\Data\`

### Classic Game Installs (pre-Morrowind catalog)

All under `E:\SteamLibrary\SteamApps\common\`. Data root is what `ClassicGameLocator`
detects; pass either it or the install root to `stats`/`archive`/`sprite`.

| Game            | Install subdir                          | Data root          | Notes                                                                                                                                                                                                                                     |
| --------------- | --------------------------------------- | ------------------ | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Arena           | `The Elder Scrolls Arena`               | `ARENA`            | `GLOBAL.BSA` has NO magic — probed by exact directory tiling                                                                                                                                                                              |
| Daggerfall      | `The Elder Scrolls Daggerfall`          | `DF\DAGGER\ARENA2` | ⚠ NOT `Daggerfall` — the Steam folder is the full title. `DFCD` beside it IS the retail 1.0 CD (Build #165, md5-identical to the redump minus 2 files) and is NOT recognised as an install — its ARCH3D.BSA is imploded inside PACKED.DAT |
| Battlespire     | `An Elder Scrolls Legend Battlespire`   | `GAMEDATA`         | ⚠ NOT `Battlespire` — the Steam folder is the full title. `3D.BS6` is a BSA despite the extension                                                                                                                                         |
| Redguard        | `The Elder Scrolls Adventures Redguard` | `Redguard`         | ⚠ NOT `Redguard` — the Steam folder is the full title (the DATA root inside it IS `Redguard`). Movies + music live only inside the CUE/BIN CD image                                                                                       |
| Fallout         | `Fallout`                               | install root       | Loose `DATA\` overrides the DATs; install is MODDED (Hi-Res patch)                                                                                                                                                                        |
| Fallout 2       | `Fallout 2`                             | install root       | Precedence: loose > `f2_res` > `patch*` > `critter` > `master`; MODDED (sfall + Killap UP)                                                                                                                                                |
| Fallout Tactics | `Fallout Tactics`                       | `core`             | 40 `.bos` archives, all plain PKZIP                                                                                                                                                                                                       |

Because the two Fallout installs are modded, real-asset tests assert **structure only**,
never content counts. ⚑ SAVES EXIST for all five classic titles since 2026-09-07 (the user played
each): resolve them through `RealAssetPaths.Classics.{Fallout1,Fallout2,Daggerfall,Battlespire}SaveSlot()`
and `FalloutTacticsSave()`. ⚠ Daggerfall and Battlespire ship EVERY `SAVEn` directory and an unplayed
one holds only a Steam autocloud stub — probe for `SAVETREE.DAT`, never for the directory. ⚠
Battlespire's `SAVEn` sit under the INSTALL ROOT, not under `GAMEDATA`; Arena's saves are loose files
(`SAVEGAME.NN`, `SAVEENGN.NN`) in its data root.
⚠ The Fallout 1 and Fallout 2 SAVE slots resolve from the STAGED BUILDS, not only from Steam:
Sample/Builds/Fallout (2023-6-13, Steam - Final)/DATA/SAVEGAME/SLOT01 (SAVE.DAT 38,339 B) and
Sample/Builds/Fallout 2 (2022-7-1, Steam - Final)/data/SAVEGAME/SLOT01 (62,871 B).
RealAssetPaths.Classics.Fallout1SaveSlot()/Fallout2SaveSlot() probe the install first and the
staged build second. ⛔ Both live Steam DATA\SAVEGAME trees emptied themselves on 2026-09-07
(only SAVEGAME — art/maps/proto survived — which reads as a cloud sync); an empty install is
NOT a missing fixture, and 15 retail tests were left unverified for a day on that assumption.

Original media is now a first-class part of the corpus (measured 2026-09-07; details on the Arena
and Daggerfall boards under "Original media"): `The Elder Scrolls - Arena (1994-10-18, PC - Final)`
(the v1.07 CD — its Arena data is
BYTE-IDENTICAL to the current Steam root, which Steam's 2026-08-31 depot update populated from it;
the disc adds only two non-Arena demos — so there is no separate Steam entry),
`The Elder Scrolls - Arena (PC Floppy - v1.04)` (8 FAT12 images; the installer
container is solved — split 96-byte directory + one LZHUF block stream — and the v1.04 `A.EXE` is a
second exe build with identical string pools at shifted offsets) and
`The Elder Scrolls II - Daggerfall (1996-9-6, PC - Final)` (the 1.0 press,
Build #165: `ARCH3D.BSA` + `DAGGER.SND` exist only imploded inside `PACKED.DAT`, and `DF\DFCD` is
this disc minus two files).

The five TES Travels titles are NOT Steam installs — each is its own build directory under
`Sample/Builds/` and resolves in tests through `RealAssetPaths.Travels.*`:

| Game            | Build directory                                                              | Root               | Notes                                                                                                                                                                                                                                                                                                                                        |
| --------------- | ---------------------------------------------------------------------------- | ------------------ | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Stormhold       | `The Elder Scrolls Travels - Stormhold (J2ME - Final)`                       | the .jar itself    | BIG-endian; 9 loose `.dat` tables, 37 `.cus`, 16 standard PNG; `../Media/<same>/` holds the two v1.0.10 JARs (the old `test_stormhold_176x208_eng.jar` was byte-identical to the release JAR and is gone)                                                                                                                                    |
| Dawnstar        | `The Elder Scrolls Travels - Dawnstar (J2ME - Final)`                        | the .jar itself    | BIG-endian; tables in `datfiles.lmp`, 43 PNG in `imgfiles.lmp`; `../Media/<same>/` holds `Dawnstar.jar` + `test_dawnstar_176x208_eng.jar`                                                                                                                                                                                                    |
| Shadowkey       | Resolve `shadowkey-ngage` in `../CorpusTool/profiles/BethesdaMultitool.json` | `system\apps\6R51` | **LITTLE-endian**; 21 zones x 12 per-zone formats                                                                                                                                                                                                                                                                                            |
| Oblivion mobile | `The Elder Scrolls Travels - Oblivion (2006-7-14, J2ME - Final)`             | the .jar itself    | BIG-endian; `.jtm`/`.cml`/`.scr` + `lang_N.txt`; `../Media/<same>/` holds the unmodified `elder_scrolls_iv_oblivion.jar` (it replaced the modified `oblivion-repaired.jar` 2026-09-21; the manifest entry dates the build)                                                                                                                   |
| Oblivion PSP    | `The Elder Scrolls Travels - Oblivion (yyyy-M-d, PSP - Prototype)` x6        | `PSP_GAME\USRDIR`  | cancelled; 6 dated UMD builds (a fan-mod repack was dropped 2026-09-08); one `GR.ARC` pack each; the UMD image itself (the `.chd` under `../Media/<build>/`) opens as the install too (2026-10-15). ⚠ Titled _Travels - Oblivion_ like the J2ME game though it is a different game; it is NOT _TES IV_, and was misnamed so until 2026-09-08 |

⚠⚠ The endianness split runs through the middle of this block: the three J2ME titles are BIG-endian
(Java `DataInputStream`) and Shadowkey, on N-Gage/Symbian ARM, is LITTLE-endian. Getting it
backwards costs days; state it in every reader's doc comment.
⚠ Every reference for these five is unlicensed — CLEAN ROOM only. Decompiled output (javap on the
JARs; the 21 decompiled `.java` files that the modified `oblivion-repaired.jar` carried left the
corpus with it on 2026-09-21, so regenerate them with a decompiler when needed) is a BEHAVIOUR ORACLE, read the way this
repo reads Ghidra output; never transliterated.

### ESM Conversion Testing

- **Xbox 360 source**: `Sample/Builds/Fallout - New Vegas (2010-8-22, X360 - Final)/Data/FalloutNV.esm`
- **Converted output**: `TestOutput/FalloutNV.pc.esm` (standard location, overwritten during testing)
- **PC reference**: `Sample/Builds/Fallout - New Vegas (2022-5-24, Steam - Final)/Data/FalloutNV.esm` (both
  byte-identical to the retired `Sample/ESM/360_final` and `pc_final` copies)

### Three-Way Diff (Primary Debugging Tool)

```bash
# Compare all three files for a record type (via main app)
dotnet run --project src/BethesdaMultitool -f net10.0 -- esm diff \
     --xbox "Sample/Builds/Fallout - New Vegas (2010-8-22, X360 - Final)/Data/FalloutNV.esm" \
     --converted "TestOutput/FalloutNV.pc.esm" \
     --pc "Sample/Builds/Fallout - New Vegas (2022-5-24, Steam - Final)/Data/FalloutNV.esm" \
     -t ALCH --semantic -l 5

# Compare specific FormID across all three
dotnet run --project src/BethesdaMultitool -f net10.0 -- esm diff \
     --xbox ... --converted ... --pc ... -f 0x0017B37C --semantic
```

### Reference Materials

- **PDB symbols**: `Sample/DebugSymbols/Fallout - New Vegas (X360)/<date> <config>/`, one folder per PDB
  with the PE it maps onto (CodeView GUID+age verified), `<date>` being the build: 2010-7-21 (`Fallout`,
  `Fallout_Release_Beta`, `Fallout_Release_MemDebug`), 2010-8-22 and 2011-2-15 (those three plus
  `Fallout_Debug`). Regenerate cvdump output beside its PDB as needed (`cvdump -t` types, `-g` globals,
  `-s` symbols); only `2010-8-22 Fallout_Release_MemDebug/globals.txt` is kept, for `tools/ShaderProbe`.
  ⚑ The pre-2026-09-07 `Sample/PDB/` trees named in older docs all came from the **2010-8-22** build:
  `Proto/Fallout_Release_MemDebug` and `Aug_22_MemDebug` → `2010-8-22 Fallout_Release_MemDebug`
  (function offsets match); `Final/Fallout_Debug_Final` → `2010-8-22 Fallout_Debug` (CHANGE_TYPE at
  lines 301695-301767); `Proto/Fallout_Debug` → presumably `2010-8-22 Fallout_Debug` too (inferred:
  the rest of `Proto/` is that build). Every PDB here declares TESForm as 40 bytes, so no source for
  the "Proto, TESForm = 24" claim exists.
- **MemDebug PDB**: `tools/GhidraProject/Fallout_Release_MemDebug.pdb` (100 MB, loaded into Ghidra)
- **Decompiled output**: `tools/GhidraProject/savegame_decompiled.txt` (save game functions)

## Ghidra Decompilation

### Setup

- **Ghidra**: `C:/Tools/ghidra_12.0.2_PUBLIC`
- **Project**: `tools/GhidraProject/XEX360Project/FalloutNV_MemDebug` (the MemDebug XEX)
- **Binary**: `Fallout_Release_MemDebug.xex`
- **Language**: `PowerPC:BE:64:Xenon` (VMX128 SLEIGH defs for Xbox 360 Xenon)
- **TEXT_BASE**: `0x82250000` (MemDebug .text section base)

### Running Decompilation

```bash
# Extract function addresses from MemDebug PDB
tools/microsoft-pdb/cvdump/cvdump.exe -s tools/GhidraProject/Fallout_Release_MemDebug.pdb | grep S_GPROC32

# Run Ghidra headless (from tools/GhidraProject/)
"C:/Tools/ghidra_12.0.2_PUBLIC/support/analyzeHeadless.bat" \
    XEX360Project FalloutNV_MemDebug \
    -process Fallout_Release_MemDebug.xex \
    -noanalysis \
    -postScript DecompileSaveTargets.java \
    -scriptPath .
```

### Adding New Decompilation Targets

1. Find the function in the PDB: `cvdump -s Fallout_Release_MemDebug.pdb | grep "FunctionName"`
2. Extract `[0004:XXXXXXXX], Cb: YYYYYYYY` → section 4 offset and size
3. Add to `TARGETS` array in the script: `{0xOFFSET, 0xSIZE, "Class::Method", tier}`
4. VA = `TEXT_BASE (0x82250000) + offset`
5. Exclude tiny stubs (Cb <= 0x10) — those are vtable redirectors

### Key Scripts

46 Java + ~190 Python scripts total. Most `run_decompile_*.py` are targeted single-function decompilations via PyGhidra.

| Script                            | Purpose                              | Status     |
| --------------------------------- | ------------------------------------ | ---------- |
| `DecompileSaveTargets.java`       | Save game functions                  | 58/58 GOOD |
| `DecompileSkeletonPipeline.java`  | NIF loading, transforms, scene graph | 36/37 GOOD |
| `DecompileSkinningMemDebug.java`  | Skinning/bone matrices               | 20/20 GOOD |
| `DecompileWeaponAttachment.java`  | BipedAnim weapon attachment          | 8/11 GOOD  |
| `DecompileAnimationPipeline.java` | Animation system                     |            |
| `DecompileHairTint.java`          | Hair tint rendering                  |            |
| `run_decompile_facegen.py`        | FaceGen morphing (PyGhidra)          | 28/28 GOOD |
| `ExtractRttiStructSizes.java`     | RTTI struct size extraction          |            |

## Build & CI

```bash
# Build EsmAnalyzer
dotnet build tools/EsmAnalyzer -c Release

# Run EsmAnalyzer
dotnet run --project tools/EsmAnalyzer -c Release -- <command> <args>

# Development build: CLI/tests, code analyzers enabled; packaging analysis deferred
pwsh -NoProfile -File tools/scripts/build.ps1 -AnalyzerProfile Development

# Full quality build, including both CLI + Windows GUI TFMs
pwsh -NoProfile -File tools/scripts/build.ps1 -Full -AnalyzerProfile Full

# Fast iteration: compiler checks remain, build analyzers are skipped
pwsh -NoProfile -File tools/scripts/build.ps1 -Action test -AnalyzerProfile Fast

# Run tests with code analysis; reuse the Development cache
pwsh -NoProfile -File tools/scripts/build.ps1 -Action test -AnalyzerProfile Development

# Run a subset (MTP runner args go after --; also works on the built exe directly)
dotnet test -c Release -p:BuildTestsOnly=true -p:AnalyzerProfile=Development -- --filter-class Full.Class.Name
tests/BethesdaMultitool.Tests/bin/development/Release/net10.0/BethesdaMultitool.Tests.exe --filter-class Full.Class.Name

# TRX report from an existing Full build (CI uses this profile)
dotnet test --project tests/BethesdaMultitool.Tests/BethesdaMultitool.Tests.csproj -c Release -p:AnalyzerProfile=Full --no-build --results-directory ./TestResults -- --report-xunit-trx --report-xunit-trx-filename test-results.trx
```

### Build Flags

- `BuildTestsOnly=true` — Skips `net10.0-windows` TFM (WinUI 3 GUI). Saves ~2 min. Safe for test runs since the test project only targets `net10.0`. Also skips the standalone WinUI app projects (`BethesdaAudioTranscriber`, `BethesdaRendererProfiler`, `BethesdaMap2DProfiler`) — they depend on the dropped GUI TFM, so each no-ops its `Build` under this flag via `eng/SkipBuildInTestsOnly.targets` (wired in through a `BuildTestsOnly`-gated `CustomAfterMicrosoftCommonTargets`). Build them with a normal (no-flag) build.
- `AnalyzerProfile=Development` is the local default. It runs the .NET SDK analyzers (latest-recommended), Roslynator 5.0.0 with Shared's `build/Multitool.Quality.globalconfig` baseline (projects named `BethesdaMultitool*`) and the test code analyzers while deferring trimming, single-file, and AOT analysis. ⚠ Sonar is gone since 2026-10-24 (`36244e964`; the installed SSAL license does not establish permission for agent-driven analysis): its former dispositions are source-review obligations listed in the shared analyzer documentation, not diagnostics to add back. `Full` is required for CI, pack, and publish. `Fast` skips build analyzers; the legacy `SkipAnalyzers=true` selects it. All profiles still enforce compiler errors.
- Development and Fast use `bin/development`, `obj/development`, `bin/fast`, and `obj/fast`. Full retains `bin` and `obj`. Match the profile on build, restore, test, and `--no-build` commands. Switching profiles preserves each cache.
- The wrapper's `-Full` includes GUI projects; `-AnalyzerProfile Full` selects complete analysis. They control different things. `-MaxNodes` limits projects; `-CompilerParallel $false` uses Roslyn's `/parallel-`. Analyzer exceptions (`AD0001`/`AD0002`) fail analyzed builds. See [shared analyzer documentation](shared/Multitool.Shared/docs/analyzer-profiles.md) for profiling and memory controls. Admission (`36244e964`): a build takes one of two machine-wide slots only while, on Windows, commit headroom (commit limit less committed bytes) is at least `-MinCommitHeadroomGB` (default 4) and available physical memory at least `-MinFreeGB` (default 0 on Windows; 4 elsewhere, where commit is not sampled); one `-TimeoutMinutes` (90) deadline covers the checkout lock, the slot and memory, and a slot or memory timeout names the last slot-held sample.

### A green build can still leave bin\ stale

⚠⚠ A GREEN build can still leave bin\ STALE. When a sibling agent's test or CLI process holds
bin\Release\net10.0\BethesdaMultitool.Tests.exe (or BethesdaMultitool.dll/.exe), MSBuild degrades
the copy to _warning_ MSB3026 ("The file is locked by: BethesdaMultitool.Tests (<pid>)") and can
still print "Build succeeded, 0 Errors" while the old binary stays in place — deliberately wrong
assertions then PASS. Checking the DLL's mtime is NOT enough: COUNT the MSB3026 lines in the
captured build output and compare obj\ against bin\ timestamps (and bin\BethesdaMultitool.dll
against src\...\bin\BethesdaMultitool.dll) before believing a test run.
⚠ Capture build.ps1 to a FILE, not through a pipe. `build.ps1 ... | tail -n` buffers until the
process exits, so a build that is queued for admission (observed at ~50 minutes on 2026-09-07) looks
like a hung command with an empty log. ⚠ A queued build prints NOTHING until it is admitted, then
`Build slot N/2; <memory sample>.`, so an empty log file means it still waits for the checkout lock or a slot.
⚠ Run `tools/scripts/build.ps1` under `pwsh` (PowerShell 7), not `powershell`: the latter is Windows
PowerShell 5.1 here and the script fails on `[SHA256]::HashData` before it compiles anything.

### Test Discipline: Synthetic Data Only

Tests use synthetic byte fixtures by default. Tests that require real game data (retail masters, BSAs, dumps) are OPT-IN behind `RUN_BUCKET_B=1` via `BucketBTestGuard.SkipUnlessEnabled()` — never auto-enabled by detecting installed games. The default suite must stay fast (~1-2 min) everywhere. Two more opt-in gates follow the same pattern: `RUN_GPU_TESTS=1` (`GpuTestGuard`, tests that create D3D devices) and `RUN_SHADER_COMPILE_TESTS=1` (`ShaderCompileTestGuard`, tests that invoke the real D3D shader compiler). The default suite's one licensed third-party data fixture, `tests/BethesdaMultitool.Tests/Resources/DialogueViews/0200AE2C.xml` (an MIT mod-author Creation Kit DialogueViews sidecar, `23463af76`), ships with its verbatim `LICENSE.txt` and a `SOURCE.md` naming repository, commit, original path and SHA-256 (its test hashes the LF-normalized bytes, since a Windows checkout may convert line endings): follow that pattern for licensed non-game data.

Every real-asset test class additionally MUST carry `[Collection(SequentialIntegrationGroup.Name)]` and load masters via `RealAssetEsmCache.LoadAsync` (never dispose the returned result — the cache owns it). Without this, xUnit runs the multi-GB parses in parallel and the suite thrashes RAM until it never finishes. A full `RUN_BUCKET_B=1` sweep takes ~7 min and is for when the relevant code (semantic loader, schema decode, profiles) changes.

Classic pre-Morrowind installs resolve through `RealAssetPaths.Classics.*` (data _roots_, not
masters — those games have no plugin file). Resolve retail masters through `RealAssetPaths.Masters.*` — never a hand-rolled probe. `Masters.FalloutNv()` / `.Fallout3()` deliberately resolve the **installed** master and do NOT fall back to the build masters under `Sample/Builds/…`: the two are different files (measured 2026-08-21: 266,840,039 vs 245,650,747 bytes, different md5), so substituting one produces field-level "failures" that have nothing to do with the code under test. Fixtures inside a staged build are read with `BuildDataFixtures` (`tests/…/Helpers/BuildDataFixtures.cs`): a path inside `Sample/Builds/<build>/…/Data`, served by the build's production Data mount. Never name an extracted tree (`Sample/ESM`, `Sample/Meshes`, `Sample/Textures`, `Sample/Unpacked_Builds`, copies under `TestOutput`); the resolver throws on those spellings (owner ruling 2026-10-14).

**A test method taking an `internal` type must itself be `internal`** (CS0051 otherwise — "inconsistent accessibility"). This bites `[Theory]` methods whose parameter is one of the internal format enums Track B keeps adding (three separate occurrences on 2026-09-06 alone: `FalloutProType`, `GpuTexturePayloadFormat`, `RwPspPixelFormat`). Mark the method `internal` rather than widening a production API or passing ints and casting — **xUnit v3 discovers and runs non-public test methods** (measured on 3.2.2, internal `[Theory]` included). The test _class_ must still be public.

Each opt-in guard must be paired with its `[Trait("Category", TestCategories.X)]` — the guard does the skipping, the trait is what `--filter-trait` selects, and a class with the guard but no trait is silently omitted from targeted runs. `TestCategoryConsistencyTests` enforces the pairing; `TestCategories` also defines `Benchmark` (measurement, not a correctness gate) and `Tool` (generator that asserts nothing).

**A test must be able to fail.** Two patterns that look green but assert nothing, both previously present and now removed:

- Bailing out with `return;` when a fixture is missing. That is recorded as a **pass**. Use `Assert.SkipWhen` / `Assert.SkipUnless` so an unavailable fixture reports _skipped_.
- Asserting one production method equals another that delegates to it (e.g. `Assert.Equal(ReadUInt32BE(s), ReadUInt32(s, 0, true))` — the flag overload _calls_ `ReadUInt32BE`). Pin an independently-known expected value instead; only then is an agreement check meaningful.

**A control must be able to DISCRIMINATE** — two lessons from the Tactics work (2026-09-07): (a) "the walk
consumed the array exactly" on a variable-stride walk is nearly free — 14 of 16 candidate stride tables
passed it, the do-nothing table included — so it is a consistency check, never a falsifier, unless the
mis-stride would run past the end; (b) a wrong field SHAPE that spans the same number of bytes is invisible
to exact tiling — Tactics' v8 tile flags are throwaway+u8, where a u16 reader stays in step and merely reads
100 instead of 0. Quote "desynchronised" and "silently mis-valued" as SEPARATE numbers; folding them
overstates what a tiling test can see.

### Source-contract tests: last resort, not first

~76 test files assert on production **source text** (`Helpers/SourceContract.cs`) rather than behaviour. This exists only because `App/**` is `Compile Remove`d from the `net10.0` TFM (csproj line ~165) and ~30 `Core/` files sit behind `#if WINDOWS_GUI`, leaving that code unreachable from the test project. The cost is real: the 2026-08-20 ReSharper sweep produced 9 test failures, 8 of them source pins broken by pure style churn with zero behaviour change.

Before adding one, apply the rule the csproj already states (line ~162): **if the logic is platform-neutral, move it to `Core/` and test it for real.** `Core/Formats/Nif/NifHeaderFormat.cs` and `Core/Formats/Ddx/DdxHeaderFormat.cs` are the worked example — the NIF/DDX header classifiers used to be private copies in `App/Tabs/`, which forced the test file to keep its own duplicate of the logic and assert against itself. A source-contract test is acceptable only when the behaviour genuinely cannot run headless (D3D12 call ordering, HLSL text, XAML markup, decompile-derived constants).

### Code Coverage

Opt-in only, via `tools/scripts/coverage.ps1` (coverlet static IL instrumentation, scoped to `[BethesdaMultitool]*`; full default suite ≈ 2 min; baseline 2026-07-20: 64% line). Coverage never runs in the default test path. Do NOT use the Microsoft dynamic-instrumentation engine — VS coverage, `dotnet-coverage`, the MTP CodeCoverage extension, and VSTest `--collect:"XPlat Code Coverage"` all deadlock instrumenting `BethesdaMultitool.dll` (collector burns 200-300s CPU to ~8 GB with the test host frozen; reproduced 2026-07-19 on a single test class). The old `-p:CollectCoverage=false` flag is gone (it bound to nothing).

### CI/CD

CI: `.github/workflows/build-and-test.yml` — builds Release + runs tests (MTP runner args after `--`; TRX artifact, no coverage) on Windows, then cross-platform CLI build on Ubuntu.

## Accessibility

The WinUI 3 GUI in `src/BethesdaMultitool/App/` has a strict accessibility regression gate. `XamlAccessibilityRatchetTests` (under `tests/BethesdaMultitool.Tests/App/Accessibility/`) scans every `*.xaml` file and asserts every interactive control (Button, TextBox, ComboBox, ListView, TreeView, Slider, NumberBox, CheckBox, ToggleButton, DropDownButton, etc.) has an accessible name via one of:

- `AutomationProperties.Name` (literal or bound — `{x:Bind}` to a Name/Title/DisplayName/Label/Text-like property).
- `AutomationProperties.LabeledBy` (pointing to a sibling `TextBlock` with `x:Name`).
- `x:Uid` (localized Resources.resw entry).
- Content-bearing controls: literal `Content=` string, or a nested `<TextBlock Text="…" />` / `<TextBlock x:Uid="…" />`.

The test runs in strict mode — there is no baseline of known gaps. Any new control that lacks one of the above fails the test with the offending file + control type + `x:Name` + XAML line number.

When adding a new interactive control: either set `AutomationProperties.Name` inline, give the control an `x:Uid`, or link it to a visible label via `LabeledBy`. Icon-only buttons should have both a tooltip (visual) and `AutomationProperties.Name` (screen-reader). Headings (`<TextBlock Style="{StaticResource SubtitleTextBlockStyle}" />`) should also get `AutomationProperties.HeadingLevel="Level1"` (page) / `Level2` / `Level3`.

Keyboard shortcuts are declared via XAML `<KeyboardAccelerator>` — WinUI auto-decorates tooltips with the shortcut hint. Add new shortcuts to `KeyboardShortcutRegistry.All` (`src/BethesdaMultitool/Core/Ui/KeyboardShortcutRegistry.cs` — deliberately in Core/ so it is unit-testable; consumed by `App/Dialogs/KeyboardShortcutsDialog`) so the F1 cheat-sheet lists them.

## Code Style

- File-scoped namespaces: `namespace Foo;`
- Private fields: `_camelCase`
- Nullable reference types: Enabled
- Prefer braces for control flow
- Async methods: suffix with `Async`
- CLI help is never a literal (since `b7382f646`): every command, option and argument `Description` is a `Cli_*` entry
  in `src/BethesdaMultitool/Strings/en-US/Resources.resw`, read through `CliText.Get` / `CliText.Format`.
  `CliHelpLocalizationTests` (default suite) builds the real command tree under a pseudo-localized catalog and fails an
  authored description that stays unchanged, or any change to command names, aliases, arity or the `mesh info --json`
  output. Help follows the GUI's language preference (`CliText.UsePreferences`, read once per invocation; English with a
  stderr warning when the preference file cannot be read).

## Key Dependencies

| Package                               | Purpose                                                             |
| ------------------------------------- | ------------------------------------------------------------------- |
| `Vortice.Direct3D12` / `Vortice.DXGI` | GPU rendering (Direct3D 12, headless sprite generation + 3D viewer) |
| `SharpGLTF.Toolkit`                   | GLB/glTF model export                                               |
| `Magick.NET-Q16-AnyCPU`               | Image processing (textures, sprites)                                |
| `System.CommandLine`                  | CLI argument parsing                                                |
| `Spectre.Console`                     | Rich terminal output (tables, progress bars)                        |
| `BCnEncoder.Net.ImageSharp`           | DDS/BC texture compression (DDXConv)                                |

Versions: the production packages shared with Multitool.Shared (Magick.NET-Q16-AnyCPU 15.0.0, SharpGLTF,
BCnEncoder.Net, SixLabors.ImageSharp, the Windows App SDK, Win2D, the CommunityToolkit controls) are pinned in
`shared/Multitool.Shared/build/Multitool.Dependencies.props`, which `Directory.Packages.props` imports: change them
there (Magick moved 2026-10-24, `4470ed54b`; Magick.NET 15 renamed `AlphaOption` to `AlphaAction`).
⚠ `Microsoft.Graphics.Win2D` is not nuget.org's 1.4.0 but Shared's x64 source build
`1.4.0-multitool.source.x64.20261024.2`, which `NuGet.Config`'s package source mapping restores ONLY from
`shared/Multitool.Shared/third_party/Win2D/packages` (`36244e964`): a restore needs the submodule.
⚠ Windows outputs carry Microsoft's package texts verbatim from `LICENSES/nuget/<package>/<version>/` (`f69138046`;
the net10.0-windows ItemGroup in BethesdaMultitool.csproj copies them beside the GUI exe and its publish, never into
the single file): the Windows App SDK 2.4.0, the Windows ML 2.1.74 it pulls in transitively (`onnxruntime.dll`; its
SOURCE.md is the Eigen source-access note) and WebView2 1.0.3967.48. Nothing compares those folders with the restored
versions, so a Shared pin bump or lock refresh that moves one must add the new version's texts by hand; the companion
WinUI apps (BethesdaAudioTranscriber and the two profilers) copy none of them.
