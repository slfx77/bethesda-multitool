# Oblivion flames: FlameNode attachment and NiFlipController playback (OB-FIRE2, 2026-10-28)

How Oblivion.exe 1.2.0416 (the 2022-6-18 Steam build, SHA-256 a8f313845c1545e9a60e1e995961eef4c033115da9443f6d756341df3c2b7dc6,
image base 0x00400000) puts a flame on a placed torch, candle, sconce, brazier or fire pit, and how it cycles the flame's
flipbook, with what BMT does. Every address is in that image. Data: Oblivion.esm and Oblivion - Meshes.bsa of the same
build. Evidence: an investigator's read (REA over Ghidra, capstone) and an independent verifier's read with unicorn runs
of the game's own code; only the verifier's CONFIRMED claims are stated as facts, its PARTIAL claims as stated
approximations (A-1 to A-4), and the design review re-read the load-bearing bytes with capstone. Labels: Read, Emulated,
Measured, Inferred, Assumed, Open.

## 1. What the game does

### 1.1 The attachment (TESObjectREFR::Load3D, 0x004E4080; vtable 0x00A46C44 slot +0x14C)

- Gate (A-3; Read in both readers): if the 3D root's extra data named exactly `BSX` (0x006FF9C0, string 0x00A7D0EC) has
  value bit 4 (`[eax+0xC] & 0x10`), the REFR header bit 7 (0x80, Turn Off Fire) clear calls the attach walker
  0x004E26F0 and set calls the detach walker 0x004DE1C0 (0x004E41C0..0x004E41F8). No LIGH field is read and base types
  are not distinguished. The projectile path 0x0069FD40 and the preload 0x0043A8F0 carry the same tests; the biped
  sites 0x00478220, 0x00479C40, 0x00479F80 and 0x0047B7D0 test BSX bit 4 only; the script commands AddFlames (0x109B,
  0x00504F70) and RemoveFlames (0x109C, 0x00505020) call the walkers ungated.
- Walk (A-1): the walker examines the node passed in, whatever its type, and recurses only into children whose RTTI is
  exactly NiNode's (`cmp eax, 0xB3FAB0` at 0x004E28B3; the detach walker at 0x004DE2E1). The exact compare is the
  verifier's read alone (its correction inside the PARTIAL claim F1); retail cannot tell it from IsKindOf (1.3).
- Name (A-1): `_strnicmp(name, "FlameNode", 9)` (0x004E2712..0x004E271A); only character 9 is read: `isdigit` gives
  FormID `c - 0x12` (0x004E2741: '0'..'9' -> 0x1E..0x27), else `isalpha` gives `tolower(c) - 0x39` (0x004E276A: 'a'
  0x28, 'k' 0x32, 'l' 0x33, 'm' 0x34, 't' 0x3B, 'z' 0x41), else no form. `FlameNode0@#3`, `FlameNode0<tab>` and
  `FlameNode01` all select 0x1E; a bare `FlameNode` selects nothing.
- Asset (A-2): 0x0046B250 is `NiTMap::GetAt(0x00B0613C, id)`, the global FormID map. Oblivion.esm defines STAT
  0x1E..0x27 (FlameNode0..9) with the ten `Fire\` models below; the built-ins 0x28..0x32 (FlameNode10..20; FormIDs
  0x00B067C0, names 0x00B06818) are created model-less only when absent (0x0044C2B5..0x0044C33D); a model path of
  length 0 attaches nothing (0x004E2810). 'm' and 't' reach STAT XMarkerHeading (0x34) and XMarker (0x3B); the other
  letters past 'k' reach GLOB, WRLD and SKIL forms whose +0x28 is not a model (undefined, Open). No retail name has a
  letter at character 9.

  | FormID | EditorID | model |
  |---|---|---|
  | 0x1E | FlameNode0 | Fire\FireCandleFlame.NIF |
  | 0x1F | FlameNode1 | Fire\FireTorchSmall.nif |
  | 0x20 | FlameNode2 | Fire\FireTorchLarge.nif |
  | 0x21 | FlameNode3 | Fire\FireTorchLargeSmoke.nif |
  | 0x22 | FlameNode4 | Fire\FireOpenSmall.nif |
  | 0x23 | FlameNode5 | Fire\FireOpenSmallSmoke.nif |
  | 0x24 | FlameNode6 | Fire\FireOpenMedium.nif |
  | 0x25 | FlameNode7 | Fire\FireOpenMediumSmoke.nif |
  | 0x26 | FlameNode8 | Fire\FireOpenLarge.nif |
  | 0x27 | FlameNode9 | Fire\FireOpenLargeSmoke.nif |

- Transform (CONFIRMED, F3): the attached object is form vtbl+0x114(0) = 0x004B2320 -> 0x004B3750(ref = null, 0); with a
  null reference every path ends at 0x004B3BEC: flags &= ~1, scale 1, rotation from 0x00B26DC4 (identity), translation
  from 0x00B3F9A8 (.bss, zero Inferred), parent cleared; AttachChild 0x0070AF00 -> SetParent 0x007074B0 stores +0x1C
  and takes the first free slot (0x004B3680). No transform is written, so the flame takes the FlameNode's world, scale
  included. TorchTall01's FlameNode1: T (0, 23.6874, 0), S 1.0392303; attached at the root instead the flame would sit
  23.69 units lower at scale 1.
- Phase (CONFIRMED, F4): every controller on the clone, on its NiTexturingProperty (GetProperty(6)) and recursively on
  every descendant gets one phase `(rand() % 1000) / 100.0` (0x004E2828..0x004E2845, 0x004DE3C0; srand(time) once,
  0x0047DF80; 100.0 at 0x00A309F0).
- BASE and FlameCap (CONFIRMED, F6): a FlameNode's children whose names pass `strncmp(name, "BASE", 4)` are detached
  first (0x004E27AB..0x004E27BD, NiNode vtbl+0x8C 0x0070B000); a node failing the FlameNode prefix and named FlameCap
  (`_stricmp`, 0x004E2875) gets flags &= ~1 on attach and |= 1 on detach (0x004DE2A8); the detach releases a matched
  FlameNode's whole child array (0x00477EF0) only when its form has a model and the used count +0xB8 is not 0; a node
  that received an attachment gets flags = (flags & ~0x10) | 2 (0x004E28EA).
- Light (CONFIRMED, F7): 0x004B1600 hangs a LIGH's point light from `GetObjectByName("AttachLight")` (0x0070AC00), else
  the root, reusing a direct NiPointLight child or creating "%s PtLight", with no transform written (0x004B178A..
  0x004B17AB); never from a FlameNode. TorchTall01's AttachLight is 14.31 units above FlameNode1.
- Extinguished (CONFIRMED as code, F8): Off By Default (LIGH +0x7C bit 0x20) or a reference below its cell's water,
  with a FlameNode holding children, sets REFR flag 0x80 and copies 0x00B3FA90..98 into every NiMaterialProperty
  +0x40..+0x48 (0x004B16AF..0x004B16D1; the value black Inferred). On a fresh Load3D 0x004B1600 runs inside the LIGH
  clone (0x004B227C) before the walker (0x004E41E6), so no FlameNode has children yet and the branch does not fire
  there (order Read, consequence Inferred).

### 1.2 The flipbook (NiFlipController::Update, vtable 0x00A7A33C slot +0x54, 0x006D1960)

- Clock (CONFIRMED, C1; Emulated: unicorn over 0x007155A0 + 0x006BB270 equals the verifier's model on 480 of 480
  samples): ComputeScaledTime 0x007155A0 sets start = t at the first update, delta = t (0 with flags bit 0); weighted =
  f32(frequency x delta + weighted); scaled = f32(weighted + phase); cycle (flags >> 1) & 3: LOOP fmod(s - lo, span) +
  lo (+ span below lo); REVERSE fmod(scaled, 2 span) WITHOUT subtracting lo (+ 2 span if negative, mirrored above span,
  + lo, 0x007156D9..0x00715740); CLAMP keeps scaled; then clamped to [lo, hi]; flags bit 4 mirrors (hi - (s - lo)).
  DontDoUpdate 0x006C36B0 skips when ACTIVE (bit 3) is clear; it computes the scaled time only when ctl+0x2C is set
  (the constructor sets 1 at 0x00715A44; whether a loader clears it is unread, Open).
- Keys (CONFIRMED, C2): 0x006D2CA0 returns the cached value at an unchanged time, else 0x006BB270 keeps the last index
  unless key.time > t, then advances while key.time < t: the segment is t_prev < t <= t_i, p = (t - t_prev) /
  (t_i - t_prev). STEP 0x006C23C0 (`fld1; fcomp p`) takes the next key's value when p >= 1; LINEAR 0x006BF070 lerps
  (0x006D3690). Past the last key the code reads key[n] with p = +inf, unreachable on retail (the scaled time never
  exceeds the stop time, the last key's time).
- Index (A-4, the verifier's emulated form): fadd 0.009999999776482582 (qword 0x00A3B150), the x87 rounding forced to
  chop (fnstcw / or 0xC00 / fldcw / fistp qword, 0x006D19E1..0x006D19F3; Ghidra prints ROUND), the low 32 bits clamped
  UNSIGNED to Num Sources - 1. Emulated: 4.49 -> 4, 4.6 -> 4, 4.99 -> 4, 4.995 -> 5, -0.5 -> 0, -2.0 -> 19, 20 -> 19, 25
  -> 19 (20 sources). Binding: source[+0x44][index] goes to the base map when the slot is below the property's base
  count (+0x26) and the map exists, else to shader map slot - 0x400; manager-controlled flips (bit 5) are driven by
  their sequence.
- Retail (C4): the ten flame NIFs hold 20 flips (flags 0x8, frequency 1, phase 0, start 0, slot 0), STEP keys, n + 1
  keys spaced stop / n, the last (stop, n - 1): six key sets (16, 1.0666667), (20, 1.0), (23, 1.15), (10, 0.5),
  (23, 0.7666667), (10, 0.33333334). These 20 controllers drive 22 billboard cards. Most target the property at
  card block + 1; fireopenmedium cards 119/136 share property 120, and fireopenmediumsmoke cards 140/158 share
  property 141. Every bound card's stored base map is its flip's source 0. Oblivion - Meshes.bsa holds 54
  NiFlipController blocks in 28 NIFs: 51 in 25 at 20.0.0.4, 3 in 3 at 10.1.0.106; all have an interpolator. At
  10.1.0.104 through 10.1.0.108 NiInterpController stores its Manager Controlled bool between the NiTimeController
  header and the Interpolator (nif.xml), so a 10.1.0.106 flip is 31 + 8 + 4 x n bytes with the Interpolator at +27.
  The three 10.1.0.106 flips are menu meshes no world places (menus\enemy health bar\health_bar01_old.nif and
  health_bar_old.nif, menus\spell effect timer\timer.nif): the bool set, flags 0x28, an NiBlendFloatInterpolator,
  81 sources, driven by their NiControllerManager sequence.

### 1.3 Census (verifier, own walkers)

- 8,032 NIFs among 20,182 BSA entries; 108 NIFs hold a FlameNode, all with BSX bit 4, and no NIF without one sets it.
- 201 FlameNode NiNodes (the 287 "FlameNode" strings include 86 NiDefaultAVObjectPalette entries): character 9 '0' 177,
  '2' 18, '4' 3, '1' 2, '3' 1; 129 pass an exact `FlameNode<d>` compare and 72 need the prefix (67 `FlameNode0@#k`,
  3 `FlameNode0<tab>`, `FlameNode01` in lecternworkstation1, `FlameNode07` in forgeopen01). All 108 files hold only
  NiNode nodes, so exact-NiNode recursion and IsKindOf recursion reach the same 201 here.
- 303 bases (LIGH 203, STAT 88, ACTI 11, MISC 1) whose model holds a FlameNode are placed by 8,841 REFRs (3,484 /
  4,804 / 552 / 1). TorchTall01 (ACTI 0x0007505D) 363 and TorchTall01NOSCRIPT (0x00079AA5) 116. 17 of 1,025,617 REFRs
  set header bit 7: EmberPile01Fake 7, EmberPile01Off 3, CathedralCryptLightFAKE 2, TestToddTorch 2,
  ActivatorFlameNode3 1, SE11c2aTorchWidget 1, Torch02 1. Only lights\torch02.nif has a FlameCap; no FlameNode file
  has a BASE child; none of these FlameNodes has authored children.
- 61 distinct LIGH MODL paths, 57 in the BSA: 42 with a FlameNode, 39 with an AttachLight.

The original string-scan census misclassified one palette entry in `lights\candleskinny01.nif`
(SHA-256 `7a2d92da25645cf589513affe52f9584eba88dac8654da94b0eb1f8517090889`). Block 14 is a
NiDefaultAVObjectPalette at offsets 1855 through 2000; its `FlameNode0` entry at 1930 points to block 21.
The scan treated that pointer (21) as an extra-data count and consumed palette strings before landing in the
next node's valid NiAVObject fields. That next node, block 15 at 2001, is `CandleSkinny01 NonAccum`, whose
children are blocks 19, 21, 23 and 29. The actual `FlameNode0`, block 21 at 2533, has no children. It receives
one flame; detaching it preserves the authored body shapes 23 and 29. The corrected counts above exclude the
palette duplicate. Synthetic attachment tests separately cover FlameNodes with authored children.

## 2. What BMT does (world view)

- The flame table (OblivionFlameForms): FormIDs 0x1E..0x41, the winning STAT's MODL at each, built from the selected
  load order (12 entries on retail). Null outside Oblivion.
- The walk (OblivionFlameAttachment.Plan) runs on each TES4-era host decode with the rules of 1.1 and returns the
  FlameNodes to attach, the shapes to drop (BASE* children on attach; a matched FlameNode's children and the FlameCap's
  shapes on detach) and the diagnostics. A reference with header bit 7 decodes as its own mesh variant (MeshId and cache
  key "#flames-off").
- The transform: a shared decoded flame NIF uses the host's extractor options; its submeshes are carried by
  S(R0)^-1 x F (vertices, normals, tangents, bounds) and R0^-1 x F (billboard node frames), F the FlameNode's model space
  from the host's own walk, R0 the flame root's stored transform, S the rotation-stripped form the walk bakes for a
  billboard root. A billboard root whose rotation is not the identity is refused (its walk discarded the rotation). On
  retail R0 is the identity, so the carrier is F.
- The contents: only render submeshes are carried, each with no source block and decoded apart from the host loop, so
  no host skin, sway, rigid track or MODS override binds to it; no Havok, rigid track or visual-soup collision comes
  from a flame; particle clouds stay rejected (FIRE-3).
- The phase: (FormID, attachment ordinal) through SplitMix64, mod 1000, / 100, a deterministic stand-in in the game's
  value set (owner call 7.1).
- The flipbook (NifFlipbookReader, NifFlipControllerPlayback): TES4-era streams only; the first NiTexturingProperty
  of the shape, the first NiFlipController on its controller chain, read at 10.1.0.104 and later (past the Manager
  Controlled bool at 10.1.0.104 through 10.1.0.108). Played: active, not manager-controlled (flags bit 5, or the stored
  bool set: Inferred to mean the same, NiInterpController::LoadBinary was not read; the three retail 10.1.0.106 flips
  set both and are refused), slot 0 over a property with a base map, STEP or LINEAR keys (or a stored value). Each frame's
  texture is acquired with the mesh; the per-draw route (blended and billboard cards: every retail flame card) takes the
  reference's phase, the instanced route the stored phase; a frame still loading shows the stored base map, and a
  capture waits for every frame. The persistent decoded-mesh format carries the flipbook and the ordinal (v103), and
  its key folds the flame table's identity.

## 3. Stated approximations and Open items

- A-1 to A-4 rest on PARTIAL claims in their agreed parts plus the verifier's single-read corrections (letters to 0x41,
  exact-NiNode recursion, truncation, the unsigned clamp); none changes a retail result, and synthetic tests pin them.
- The phase is a hash, not rand(); the clock is evaluated fresh from the viewer clock (the game accumulates per
  update; equal on the 480 emulated samples); APP_INIT counts from the viewer's zero; past the last key the last
  value is returned; the index sum is a double, not x87 extended (O-6).
- The point light stays at the reference origin (F7 hangs it from AttachLight; owner call 7.3). Property inheritance
  from the host chain into the flame is not applied. The attached-node flags write is not modeled. Off-by-default and
  underwater LIGH hosts keep their flames, as a fresh Load3D gives them; the black emissive of 0x004DF1A0 is not
  applied.
- Flipbooks cycle in world view and in live Model Tools and Assets previews for controllers carried by the
  selected NIF itself. Tiles keep the stored base map (frame 0, the game's frame at time zero and phase zero on
  all 20 flame flips). FlameNode flames attach only where a load order exists (owner call 7.2). Standalone material
  animation does not use the skeletal clip transport or its loaded-clip label. Native TES4 previews retain the
  billboard mode and node frame; their geometry omits the authored billboard rotation so camera facing is applied
  once. Direct GLB builds keep authored transforms because GLB does not represent this camera-facing behavior.
  Flips of other games are not played
  (only Oblivion.exe was read).
- Open: the writers of NiGeometry+0xBC for a TES4 shape with no shader property (O-9: NiDX9Renderer's draw entries
  0x007672F0 and 0x00767520 fall back to the NiD3DDefaultShader at renderer+0xA94, whose slot 10 calls the
  fixed-function apply 0x00776880); biped torches, the projectile path and AddFlames / RemoveFlames; letters past 'k'
  at character 9; ctl+0x2C; the x87 precision under D3D9; the NiFlipController delta form below 10.1.0.104 (no retail
  stream); NiParticleSystem (FIRE-3).
