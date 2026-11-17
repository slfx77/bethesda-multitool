# Settled: Oblivion engine rules

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
These topics are settled: do not re-derive what they record. New settled topics for this area go
here, and CLAUDE.md gets only their name.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## From DO NOT RE-INVESTIGATE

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
  NpcWeaponAttachmentResolver): an item with BMDT bit 13 (the shield slot) is a rigid model attached to the node its ONE
  model root's `Prn` NiStringExtraData names (inline SizedString names; the extra data is found by exact name before its
  type is checked, 006FF9C0/00479176), the node name compared CASE-SENSITIVELY (NiNode lookup 0070AC00 -> 007073F0).
  00479288 calls NiNode slot +84 (0070AF00), whose setter 007074B0 changes only the parent pointer (it first detaches
  the child from its old parent, 007074CA: that is what pulls Scb out of a weapon model), so the model keeps its own
  local transform (no root rotation cancelled or applied twice). A missing, duplicated or non-string Prn, more than one
  root or a parent absent from the actor's pose OMITS the shield with a warning: ⛔ never the left-wrist rule BMT used
  before (Fallout 3's). Actor tiles redraw (ActorThumbnailRecipe revision 13).
- **Oblivion actors stand with the weapon sheathed** (2026-11-17, `66046e482`; Oblivion.exe 1.2.0416,
  read and checked by a second reader): every process starts with the weapon not drawn (0064B521..0064B527), and a
  standing actor plays the plain Idle (`_male\idle.kf`): 005E5690 adds a weapon prefix only while the weapon is drawn or
  wanted drawn. The weapon setter resets the model root first, rotation identity and translation zero (00B3F9A8), scale
  kept (004799AA..004799D2), then the weapon slot goes through the shield's attach routine 00479140 (from 00479A07): the
  root's `Prn` names the node (SideWeapon for one-hand blades and blunts, BackWeapon for two-handers, staves and bows in
  the shipped meshes; case-sensitive), and the object named `Scb` (exact case) is taken out of the model and hung as the
  node's second child with its own local transform (0047928A..004792AB). For a high or middle-high process 00656270 then
  turns a sheathed staff half a turn about X (00A449C0) and a sheathed bow 0.116465814 rad about X with translation (0,
  26.726, 0) (00A72D4C, 00A72D48); BMT applies both (an actor loaded near the player); a low-process actor keeps the
  identity. That routine turns child 0 of the TYPE's sheath node (006508D0: types 0 and 2 SideWeapon, 1, 3, 4, 5
  BackWeapon); BMT applies the turns only when the model hangs on that node (INFERRED; no shipped staff or bow hangs
  elsewhere). No Prn, a non-string Prn or a Prn parent the skeleton lacks: a warning and the WHOLE model, scabbard
  included, on "Weapon" ("Torch" for a bow), else the actor root (00479A21..00479AB3); for a near actor 00656270 with
  the drawn flag false then moves child 0 of the hand node to the sheath node, so BMT places that whole model on the
  type's sheath node, reset and turned there ("Weapon" or "Torch" only when the skeleton lacks the sheath node, then the
  actor root): INFERRED by composing two read statements, not read as a branch of its own. A skinned weapon model is
  never attached (004799E4). ⛔ Never pose the body with onehandidle.kf or hang the weapon on "Weapon" for a standing
  actor (BMT did both until `66046e482`). Read, not built: drawn, only child 0 of the sheath node (the
  blade) moves to "Weapon" (a bow to "Torch"), the scabbard stays; the drawn idle follows the WEAP type with the
  fallbacks TwoHand or Bow to OneHand, Staff to TwoHand then OneHand. The tile revision 17 to 18 is global: every game's
  native actor tile redraws once, and `generate-actor-thumbnails` needs --force. Measured (2026-11-17, weapon census
  over Oblivion - Meshes.bsa 113 files, DLCShiveringIsles - Meshes.bsa 43, Knights.bsa 2): 158 weapon NIFs; Prn
  SideWeapon 84, BackWeapon 55, Quiver 18, no Prn 1 (forkofhorripilation.nif); a node named Scb in 44, all SideWeapon
  models; skinned 0 of 158; every shipped root and Scb node at the identity (second reader). Only the PC program was
  read: the route is chosen by the game value, so an Xbox 360 Oblivion actor takes it, the Xbox 360 program assumed the
  same and not read. Creatures are unchanged and out of scope (the read: a creature without a sheath node stands drawn).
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
- **Oblivion screen effects: None, Bloom and HDR** (2026-11-13; Read statically, nothing run, by an investigator and an
  independent verifier, whose virtual addresses these are; Oblivion.exe 7,898,624 B, OblivionLauncher.exe 1,662,976 B,
  Oblivion_default.ini 12,766 B): Oblivion has three screen-effect modes of its own: none, Bloom (the blur shader) and
  HDR. The launcher's dialog 255 'Oblivion: Options' groups them as 'Screen Effects' (1077), radios None 1065, Bloom
  1066 and HDR 1067 (string 308 'HDR (unsupported)'; 284 and 285 make HDR and antialiasing exclusive). Its handlers
  (None 0x405D92, Bloom 0x405DAC then 0x405DF1, HDR 0x405EBE) set the blur flag 0x418D44 and the HDR flag 0x418D45 to
  0 / 0, 1 / 0 and 0 / 1; the two settings, bUseBlurShader:BlurShader and bDoHighDynamicRange:BlurShaderHDR, are READ at
  0x405212..0x405244 (lookup 0x401290, parse 0x404C60, default 1) and WRITTEN at 0x404D89..0x404EEE (the flag == 1 as
  "%i", 0x401090), then 0x401120, whose WritePrivateProfileStringA is at 0x401182. ⛔ 0x405212 is the read, not the
  write. The shipped INI sets bDoHighDynamicRange=1 and bDoImageSpaceEffects=1 and has no bUseBlurShader line; the
  compiled Settings {value, name} are {1, 0xA3E810} at 0xB06DE4 (HDR), {1, 0xA3E5A0} at 0xB06D34 (blur) and
  {1, 0xA3E434} at 0xB06CC4 (bDoImageSpaceEffects). The game's switch 0x4987AE: the HDR byte 0xB43070 =
  bDoHighDynamicRange && bDoImageSpaceEffects && byte 0xB350D6 (HDR support: Inferred), and on that path the jmp
  0x4987D0 -> 0x4987ED zeroes the blur byte 0xB43073; else 0xB43070 = 0 and 0xB43073 = bDoImageSpaceEffects &&
  bUseBlurShader (0x4987D2..0x4987ED). ⚠ HDR wins: both settings at 1 (the shipped state) is HDR with no blur glow, and
  the blur glow also needs bDoImageSpaceEffects. The renderer report (0x498C0F) prints 0xB43073 as "Bloom lighting"
  (format 0xA3E060) and 0xB43070 as "High dynamic range" (0xA3E07C): a report line, not the switch. In game,
  0x5DFDF3..0x5DFE04 toggles bUseBlurShader (the Bloom toggle); with it off and HDR on (0x5DFD3B) the menu builds the
  warning '%s %s %s %s.' (0xA6DD84) from the GMSTs sHDR 0xB3B768, sNotSupported 0xB3B750, sBloom 0xB3B770 and sTurnedOn
  0xB3B758 as the format's arguments in that order (pushed last to first; initializers 0x9FCEA0..0x9FCF3F; the exact
  sentence, formatted through 0x402E30, Inferred); its reset 0x5DFF1F..0x5DFF62 sets HDR = (call 0x5DDD00 != 0) and
  Bloom its opposite (0x5DDD00 as an HDR support check: Inferred). Shaders (all 19 packages walked to their end): ISBLUR
  in every package (5 pso and 5 vso; shaderpackage001 only 2 and 3); the 8 HDR*.pso and 8 HDR*.vso only in 010 to 019;
  RTTI BlurShader, BlurShader_P20 and HDRShader. That packages 001 to 009 leave Bloom the only glow is Inferred. Open:
  the Bloom chain itself (BlurShader and ISBLUR: named, not reversed). BMT offers its Bloom choice for Oblivion as a
  stated stand-in, ClassicSdrBloom; the games with and without such a mode and BMT's rule are under Fallout 3 / New
  Vegas screen effects in fallout3-newvegas-engine.md.
