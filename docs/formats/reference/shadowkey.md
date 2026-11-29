# Shadowkey

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## Notes that followed `classic map` in the command list

```text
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
#   & 3 adds ROWS (the bank pointers are row offsets). ⚠⚠ NOT per-pixel Gouraud (EMULATED 2026-11-11, `575b80b96`,
#   binding verifier: a model exact on 3,415,552 of 3,415,552 game pixels; doc section 5): all four zone rasterizers
#   draw a scanline at ONE row ((La + Lb) >> 9) + k when its left minus right end light lies in -0x800..+0x800
#   inclusive, else row ((La + j S) >> 8) + k, S = ((Lb - La) floor(65536 / w)) >> 16; no clamp; edges start at the raw
#   vertex light, no prestep. Inferred, not emulated: a triangle whose three lights lie within 0x800 (84.9% of retail
#   triangles at zero view distance) mostly draws one row per scanline (the edge walk's drift can still ramp a light
#   range near 0x800); BMT, interpolating per pixel, differed there by as many as 4 rows in the tested samples; no bound
#   is established. The span rule waits for a Shared screen-span interpolation, requested 2026-11-11. Open: 0x100581DC,
#   an unreferenced 16-bit twin. Qualified by the foundation (2026-11-11) with the focused cases
#   (ShadowkeyZonePaletteLightTests); not yet checked in the GUI. The game never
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
#   per shallow span, Emulated); not drawn: the texel mask (C7), the far spans (C6), flicker, full-bright,
#   quarter light, the scroll. The October 26 stand-in (one row per triangle at its centroid, zero view distance, no
#   fog) stays a Constant program one switch away (ShadowkeyPaletteLightEnvironment.Program, the palette light design's
#   owner call O6); unattached readers (mesh info, `mesh convert` on its default `--light game`, Assets, gate 2's Hop A,
#   the 2D floor plan) keep the 9,771 variant images; since `1ff9b2dd2` `mesh convert --light none` writes the base
#   images (`<stem>.ztxNN`, the indices through the zone's .pal), no light-row variant
#   (docs/formats/classic-export-light-20261111.md). 2D map: lit floor plan, rows in EXACT integers (⛔ a float64 blend
#   drops a row on 757 pixels); a zone whose visible surface has a texture shift 8..31 keeps the height ramp (c0357b458
#   bound; retail 1..7).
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
#   Labels (`11a8afb39`, owner card 2026-10-28 choice 5): a placement whose Init calls SetName with an id other than 14
#   ("Unnamed") and a non-empty name reads "<in-game name> (<script stem>)", the stem the stored .ent field after its
#   last \ or / without .s, not case-folded, omitted when it equals the name ignoring case
#   (ShadowkeyWorldMarkers.PlacementLabel(row, definition, state): the 2D marker, its hover text, the 2D and 3D titles);
#   other rows keep the stem, entity, instance fallback. 1,849 retail rows call SetName; how many show both names and
#   how many still share a label is Open (printed, not pinned, by the Bucket-B
#   ShadowkeyScriptStateRetailTests.TheLabels_NameTheScriptBesideTheInGameName). English literals as the adapter's other
#   labels; no Shared change. Qualified by the foundation (2026-11-11) with the focused cases
#   (ShadowkeyWorldMarkerLabelTests) and that original case (its 1,849 rows asserted); not yet checked in the GUI.
```

## Billboards: the effects a level script creates at load (read 2026-11-17)

Read from 6R51.APP by the Bethesda session and checked by a second reader (the reading and its check under
TestOutput/matrix-plan-20261116/SK-BILLBOARDS-RE, re/READ.md and verify/VERIFY.md: 62 claims, 50 confirmed, 9 in
part, 2 refuted, 1 not reached); the retail numbers are measured through the tree's own readers.

- No zone file places a sprite. A 3D billboard is an entity the program creates while it runs. The only ones a zone
  holds when it opens are those its level script creates in Init (the script InitLevel names with "%s\%s.s": the
  zone's root .s, Inferred from the format string) with
  Level.CreateEffect(first, last, mode, x, y, z, rate, life, kx, ky): 13 in retail, crypt1 8 (global.spr 181 to 192,
  lines 60 to 63 and 65 to 68 of crypt1.s) and twilite 5 (193 to 204, lines 20 to 24 of twilite.s), every one
  unconditional with receiver Level and ten integer literals. The other 19 zones have none. The other five creating
  methods (CreateSprite, CreateProjectile, AttachEffect, SetSpriteAttach, DoFireExplosionEffect) occur in none of
  the retail install's 1,535 scripts. CreateEffect occurs once more as text: line 25 of blaze.s (an item script,
  in its HitTarget member) is a commented-out Level.CreateEffect, which is no call. Projectiles, impact
  explosions, burning, hit sprays and attached pictures exist only in play and are not shown.
- The slot is a global.spr slot, used directly. <zone>_sprites.txt is a LOAD LIST (18 zones 215 slots; azra, ghstpass,
  snowline 191, without 181 to 204), never a remap; a slot no list loaded is empty and draws nothing, and an effect
  enters the draw list only if its creation slot was loaded when it was created. Whether a slot an earlier zone or
  the menu loaded stays loaded is not read; no retail effect depends on it.
- Place: (x, y, s16 z) in the .ent units, the picture's bottom center. NO 64-unit drop (that is the mesh drawer's).
  Rows are not flipped (only .zon rows are stored flipped): all 13 stand on open cells, 12 on their floor (crypt1's
  seventh 368 above it).
- Size: half width (s16(kx x w) x w) >> 8, height 2 x ((s16(ky x h) x h) >> 8), w and h the drawn slot's own size
  (at load the creation slot's; 16 x 64 for all 24 frames), used TWICE. The linear rule gives 16 to 32 units tall;
  the read rule gives crypt1's columns 4 to 8 tiles tall (two reach 256 through their ceilings, as the game draws
  them). No device capture confirms it.
- Facing: a rectangle in the camera's plane at the origin's depth, upright on the screen under pitch, never mirrored.
  BMT declares it unlocked with the camera's roll (front -Y, up +Z), not locked about up as the other games' cards.
- Texels: the 3D path leaves out the SOURCE texel at each row span's first column, at any scale; the 2D blit draws
  it (19,436 pixels over the 253 sprites: no row's first pixel is a keyed entry). ShadowkeySprite.ToImage stays the
  2D form; ToBillboardRgba and ToBillboardImage are the 3D form (ToBlitRgba the 2D form exact for every sprite). The
  mesh skin's one-word shift does not apply.
- Color: the sprite's own palette entry, 0x0F0F keyed, unlit and unfogged. Blend: mode 0 opaque; mode 1 by
  (level + 31) >> 6: 0 nothing, 1 25%, 2 50%, 3 75%, else opaque; any other mode draws nothing. The mixes are sums
  of the shifted 4-bit color codes, each channel floored. Retail: 50% (Level.CreateEffect keeps level 0x80).
- Frames: a tick adds (dt x 15 x rate) >> 8 to the 8.8 frame, so one frame lasts 65,536 / (15 x rate) dt units,
  34.1 at retail's rate 128, and the frames loop; life 0 makes an effect immortal (every retail call). The unit of
  dt is NOT READ.
- BMT (`788cf63a4`): ShadowkeyLevelEffects reads the Init's Level.CreateEffect calls (literal calls only, decimal
  integers as the script reader folds them: a conditional call, one with fewer than ten arguments and one with any
  other argument are listed and not placed; another receiver, another case of the method, the other creators and the
  calls outside Init are named in at
  most 16 notes); ShadowkeyBillboardPlacement resolves each (drawn, or the first reason in a fixed order: the call,
  the pack, the slot, the residency, the mode, the level, the size); ShadowkeyBillboardRules holds the arithmetic.
  global.spr is read only for a zone whose Init holds a call that runs. The 2D map (Explore > Maps, classic map
  export) has a layer "Effects at load" in a zone with effects: one marker per call with a place (element family 5,
  at (x, -y), disabled when the game would not draw it; the PNG export draws no disabled marker), labeled "Effect N
  (sprites F to L)", with Inspection rows (the call and its line, the place, the cell, the height above the floor
  through ShadowkeyFloorQuery, the sprite, the size by the rule, the facing, the blend, the light, the frames, the
  lifetime, whether it is drawn). The zone geometry's Inspection has an "Effects" row in every zone. The legend
  category "Effects at load" is in every zone's legend. Since `37934ac9d` the 3D view (Explore > Maps and
  render classic-world) places one instance per drawn effect after the placements (id family 5, key
  shadowkey/billboard/<slot>/hw/<hw>/hh/<hh>/blend/<t>, the translation to the call's (x, y, z) with no 64-unit
  drop): a one-node document of the creation slot at the call's first frame (ShadowkeyBillboardDocuments: image 0 the
  2D form, image 1 the 3D form derived from it, a nearest clamped sampler), in the layer set shadowkey.zone.effects,
  labeled "Effects at load" (one switch in the Layers settings, on by default; --hide-layer shadowkey.zone.effects
  in the capture), selectable with the same identity as its 2D marker. Its blend is a material of its own named
  shadowkey.effect/global.spr#<slot>/blend/<t> (ShadowkeyBillboardDocuments.Material, the one place;
  IsEffectMaterial tells it apart), whose ordinary alpha is the game's share.
- Stated: the creation slot is taken as the call's first frame (which slot the effect holds right after
  Level.CreateEffect is not read; in retail it decides only which of twelve 16 x 64 pictures stands). The 3D view
  shows the first frame only (one frame lasts 65,536 / (15 x rate) dt units and the unit of dt is NOT READ). Since
  `63e0d98d0` a blended effect is mixed on the display-encoded colors by the picture's share (Shared's stock display
  blends: the world view and render classic-world declare the reached Blend effect materials through
  ShadowkeyDisplayBlends.Select and the App's ClassicWorldDisplayBlends.Create), where the game sums shifted and
  masked 4-bit color codes, each channel floored (ShadowkeyBillboardRules); that 4-bit floor is NOT reproduced (our
  arithmetic, taking a 4-bit code c to show as 17 c, as these notes assume, not measured: a full channel over black at
  50% gives 127 or 128 of 255 here against 7 x 17 = 119; the former linear-light mix gave about 188). A zone with a
  drawn effect (crypt1, twilite) declares no screen background, and every zone's ordinary clear is black
  (ShadowkeyDisplayBlends.FrameClear), also with "Effects at load" hidden; a zone without effects keeps its black
  screen background and its pictures (Measured 2026-11-29 at 1920 x 1080, the build before against the build after:
  no pixel of azra's start view differs, nor of Redguard's START or Daggerfall's Privateer's Hold; in crypt1 and
  twilite only pixels inside an effect differ, each darker or equal), and its receipt's appearance.background reads
  0 instead of 0.04. The receipt records request.displayBlendsDigest, a request fact: render classic-world-compare
  refuses a pair under different declarations. An opaque effect (mode 0, none in retail) is not declared and the
  zone's Inspection says so ("Effects not mixed"). Nobody has looked at the mix in the app window yet. Blended
  pixels write no depth and mix with the lit, fogged picture behind (the game writes
  depth; that it mixes with the ground before its fog is Inferred from the blend path, which reads the destination
  with its fog nibble cleared); blended pictures are drawn last, far to near (the
  game draws billboards after the ground in entity order, unsorted); the game's 176 x 208 limits and its cell list are
  not applied; texels are sampled at pixel centers (the game's step is truncated). Not in the whole-zone document:
  mesh info, mesh convert and the Assets preview of a zone file hold no billboard.
- Open: the unit of dt; the slot right after creation (taken as first); the level-script file rule; whether a slot
  loaded earlier stays loaded; what CreateEffect does with fewer than ten arguments or a non-integer one; a device
  capture of the columns; the entity array's order. Bucket B: ShadowkeyBillboardRetailTests,
  ShadowkeyBillboardSceneRetailTests, ShadowkeyScriptStateRetailTests (its crypt1 and twilite instance and key counts
  include the effects). Not yet checked in the GUI.

## Strings as records (since `5b06bd9f3`)

- **Records.** One `STXT` per entry of `stringtable.eng` (ShadowkeyStringRecords, through
  ShadowkeyRecordSource.Populate; in the record order they follow the zone and pack records): FormID domain 0x78,
  outside the zone and pack domains 0x48 to 0x4B, index the
  entry's 0-based id (`0x780000B3` is string 179); EditorID `String` and the id in at least four digits (`String0179`).
  Fields in this order: Id; Text, the English exactly as stored (an empty entry is empty, trailing spaces stay);
  TextFre, TextGer, TextIta, TextSpa, that language's text of the same id, when its file exists; TextEuk, only where
  the `.euk` text differs from the English or a sentence applies; Length, the English text's UTF-16 code units;
  SameAsEnglish, the languages among fre, ger, ita and spa (in that order) whose text of the id equals the English,
  compared ordinally, when there is one. FULL name: the English on one line, cut at 60 characters; none when that is
  empty, so an empty or blank entry has no FULL name. Nothing is repaired. The tables' bytes are read only by
  ShadowkeyStringTable.Parse (little-endian UTF-16: a u32 count, then per entry a u32 count of code units with the
  terminator and the units).
- **The English table decides** (the owner's call O6, English). An install without `stringtable.eng` gets no string
  record, whatever other tables it holds. A present English table that does not read, is larger than 16 MiB or holds
  more than 2^20 entries stops the load, refused rather than cut, as every present, malformed file of the source does.
  Another table never stops the records: one that does not read puts `(not read: <reason>)` in its field of every
  record (the reason is the parser's message, or that the file passes 16 MiB, or that it did not read); one with fewer
  entries than the English shows `(stringtable.fre holds N entries; none has this id)` on the ids it lacks, and entries
  past the English count are not shown.
- **Retail** (Measured 2026-11-17 by a census script that shares no code with the reader; pinned by
  ShadowkeyStringRecordsRetailTests): all six tables declare 4,082 entries and are consumed exactly, so 4,082 `STXT`
  and 13,447 Shadowkey records in all. Texts: 0 "YOU ARE DEAD.", 14 "Unnamed", 32 "Assassin", 179 "-----", 182
  "More", 4077 "Accept", 4078 "Back", 4081 "Game terminated by the host " (with its trailing space). The `.euk` table
  equals the English entry for entry, so no record carries TextEuk. Empty English entries: 1964, 2262, 2263 and 3297;
  714 is one space; French is also empty at 714, Italian at 714, 2335 and 2560. Entries equal to the English: French
  234, German 168, Italian 228, Spanish 196. The longest English text is 241 code units. Inferred from the sizes: the
  texts of the five distinct tables come to about 1.7 MiB of UTF-16 held while an install is loaded; the load's wall
  time and memory were not measured here.
- `list <application folder> -t STXT` lists the strings; `show <application folder> String0179` prints one (Id, Text
  "-----" and the four other languages); `diff` between two installs pairs them by id. The Records tab lists them under
  its generic group with the four letters as their kind (Inferred, not looked at). Whether an `STXT` EditorID can equal
  another record's EditorID, ignoring case, was not measured; the retail test checks it. Not yet looked at in the app.

## Scripts as records (since `f11958839`)

- **Records.** One `SSIM` per file of the script index (ShadowkeyScriptInventory: every path below the application
  directory whose character two before the end is '.', the one rule of ShadowkeyScriptFiles; two spellings of one key
  keep the ordinal-first), through ShadowkeyScriptRecords and ShadowkeyRecordSource.Populate, after the string records:
  FormID domain 0x76, outside the zone and pack domains 0x48 to 0x4B, index the 24-bit name hash (ClassicNameHash, case
  ignored) of the key, the relative path with `/` as `\` and ASCII letters folded to lower case. A collision of two keys
  stops the load ("widened rather than renumbered"); nothing renumbers. EditorID: the key WITH its extension, every
  character that is not a letter or a digit as `_` (`azra_s`, `monsters_priestess_almathea_s`); without the extension
  it would equal 26 zone and mesh EditorIDs (the 21 zones and the meshes azra, dagger, door, door02, shadowkey, spider).
- **Fields,** in this order: File, the relative path as the install spells it (also the FULL name); Folder, the part
  before its last backslash, or `(root)`; Bytes, the bytes read, else the listed size; LineEndings, when the bytes were
  read; PlacementsLoading, the created `.ent` rows of all zones that load the file (a row whose entity id read signed is
  above 1 and whose script field passes the load rule, keyed the same way; `entities.txt` names are never used);
  ZonesLoading, `<stem> <rows>` per zone with such rows, joined by ", ", in the order the zones are visited, when there
  is one; OtherSpellings, the later spellings of the key (they get no record), when there is one; then Source, the
  bytes as Latin-1, every byte one character (U+0000 to U+00FF), no line end converted, nothing trimmed or replaced, or
  SourceOmitted, why there is none. Since `1e8fafea3` BMT's Simkin reader adds fields after LineEndings: Reader when the
  bytes were read, then Members, Skipped and ReaderNotes when each has a line (see "The reader's fields" below).
- **Line endings** are counted on the bytes in one pass: a CR followed by an LF is one CR LF (both bytes taken), any
  other CR a lone CR, any other LF a lone LF. The kinds present, in the order CR LF, CR, LF, give `none`, `CR LF only`,
  `CR only`, `LF only`, or `mixed: ` with each kind and its count (`mixed: CR LF 120, CR 3`).
- **Bounds.** At most 65,536 script files below the directory (more is refused rather than cut); a file listed above
  1 MiB keeps its record with its listed size and SourceOmitted "the install lists the file at N bytes, more than the
  1048576 bytes a script record keeps"; a file that does not read, "the file did not read"; the sources are kept in key
  order while their total stays within 16 MiB, and from the first file that would pass it every later record whose file
  was read reads "the install's script sources pass the 16777216 bytes the records keep together". A listed file within
  1 MiB is read whole once, past the total too, for its Bytes and LineEndings.
- **Retail** (Measured 2026-11-17 by a census script that shares no code with the source; pinned by
  ShadowkeyScriptRecordsRetailTests): 1,535 `SSIM`, 14,982 Shadowkey records in all; 1,535 distinct hashes and
  EditorIDs, no path with a non-ASCII character, no key with a second spelling; 1,057,138 bytes in all, the largest
  crypt1\shadowkeygate.s (21,784), the smallest delfhide\chest_verminbomb.s (0 bytes: an empty Source); line endings
  CR LF only 1,367, CR only 6, mixed CR LF and lone CR 157, none 5, LF only 0; one file, options.s, holds a byte of 0x80
  or more; the SHA-256 of six files and of all 1,535 sources in key order equal the files' own. 508 records have
  PlacementsLoading above 0, 2,443 rows in all; the 5 rows naming the absent teleporter.s count nowhere. The five files
  with no outer brace (delfhide\chest_verminbomb.s, chest_warpaint.s, lockeddoor_10.s, lockeddoor_5.s,
  erthcave\skyrim.s) are records like any other. No script EditorID equals a zone or pack record's EditorID, ignoring
  case, and every script EditorID ends in `_s`, which no string EditorID does (`String` and digits). Inferred
  from the sizes: the sources come to about 2.0 MiB of UTF-16 held while an install is loaded; the load's wall time and
  memory were not measured here. The per-zone lists of ZonesLoading are checked only for their sums.
- `list <application folder> -t SSIM` lists the scripts with their paths; `show <application folder>
  monsters_priestess_almathea_s --full` prints one with its whole source (`show` cuts a value at 2,000 characters
  without `--full`). A source that holds lone CRs overprints its lines in a terminal: the field is exact, the terminal
  is not. `diff` between two installs pairs scripts by the hash of their path. The Records tab lists them under its
  generic group with the four letters as their kind (Inferred, not looked at). Not yet looked at in the app.
- **The reader's fields** (since `1e8fafea3`, ShadowkeyScriptReaderFields). Each file that was read is parsed once by
  BMT's Simkin reader (ShadowkeySimkinScript.ParseText, the member walk unchanged), and its record states what that
  reader made of it (and, since the point "Statements and blocks" below, each kept method's statements). Reader, one
  line: `BMT's reader: N methods kept; T tokens skipped`, then ` in R runs`, `; K
  tolerated` and `; see ReaderNotes (their line numbers count LF only)` where they apply; "kept" never stands without
  the tokens skipped, 0 included. A file whose walk found a member list but no method reads `BMT's reader: no method
  kept (the member list holds no method); ...`; only a file the walk did not read says `not read by BMT's reader:`
  and the reason (no `{`, past the reader's 65,536-byte budget, more than 100,000 tokens). Members, one line per
  member the walk met, in file order: `Name(p1, p2), line L` for a kept method, and for the others `: a later member of
  this name; BMT's reader keeps the first`, `Name, line L: no body; skipped`, `: its parameters run to the end of the
  file` or `: field`. Skipped, one line per run of tokens the walk passed over: `line(s) A[ to B], where: n tokens:
  preview`, where is `before the list`, `at member level` (`, all names` when every token is an identifier: a fact,
  not a reading as fields), `between a body and its ]`, `in a member with no body` or `after the list`; the preview
  is the first eight tokens (a string in quotes, a control character as `\x` and two hex digits), then ` ...`, cut to
  120 characters. ReaderNotes: the reader's own notes verbatim. Lines in Reader, Members and Skipped count CR LF, LF
  and a lone CR each as one line end (ShadowkeySimkinLines); the reader's own lines, and so ReaderNotes, count LF only:
  they differ in 163 files (Measured); the files that hold a lone CR are 6 CR only and 157 mixed. Bounds: 1,024 member lines, 256 skipped
  lines and 64 notes per record, then `... and N more`. A file past the reader's budget keeps its Source.
- **Retail** (Measured 2026-11-17 by a census whose member walk copies the reader's, sharing no code with it; pinned
  by ShadowkeyScriptReaderRetailTests): 5 files are not read (no member list: delfhide\chest_verminbomb.s,
  chest_warpaint.s, lockeddoor_10.s, lockeddoor_5.s, erthcave\skyrim.s); 3 are tolerated, each "a method has no
  closing ]" (crypt2\exit.s, crypt2\pedestal_entity.s, dstar_e\thief_convoasdf.s); 48 skipped runs in 39 files (35 at
  member level with 154 tokens, 9 after the list with 12, 3 between a body and its `]` with 20, 1 in a member with no
  body with 7); 4,243 kept methods, 5 later methods of a kept name (actionqueue.s OnRightSoftKey, configkeys2.s
  ConfigKeys2Back, MenuQuit in dstar_e\chest_loota.s, chest_lootb.s and chest_lootc.s), 1 method with no body
  (raiders\shadowloot.s MenuQuit, line 60), 620 fields. delfhide\blanden_grizzle.s keeps Init, OnHit and OnKilled
  while its OnUse (16 tokens between a body and its `]`) and OnDecay (24 tokens at member level) are skipped. In the
  six CR-only files every member stands on the reader's line 1 and on its true line in Members (crypt1\azra_zombie_q65.s
  Init at 2 and OnKilled at 33). What the game does with skipped, refused or tolerated text is not read.
- `show <application folder> delfhide_blanden_grizzle_s` prints the four fields up front with the others; `list
  <application folder> -t SSIM` is unchanged. Not yet looked at in the app.
- **Statements and blocks** (since `1e8fafea3`, ShadowkeySimkinStatements). The records cut each kept method once per
  file at load, from the tokens the reader kept (no second lexer; the world view does not cut). Blocks: a `{` after
  `if (...)`, `while (...)`, `for (...)`, `foreach (...)` or `switch (...)` opens a block of that keyword (the `)` right
  before the `{`, its matching `(` right after the keyword, no brace between), even when other tokens stand before the
  keyword in its statement: those tokens are a statement of their own; a `{` right after `else` opens an Else, paired
  with the If whose `}` stands right before the `else` in the same block (otherwise the cut keeps the note `else at
  line N follows no if block`, which no script field prints); a `{` that ends a `case` label opens a Case; any other
  `{` a plain block.
  Statements: runs of tokens that are neither head tokens nor braces, cut after each `;` at parenthesis depth 0; the
  depth starts at 0 with each statement and never goes below 0, and a brace or a head ends a statement at any depth.
  A statement that starts with `return` is a Return; one still inside an open parenthesis at its end is Unclosed; one
  call chain (`a.b(1).c()`: the LAST call is the statement's call) is a Call; one free `=` (not part of `==`, `!=`,
  `<=`, `>=` or `+=`) at depth 0 is an Assignment, or a Call assigned to its target when the value is one call chain;
  anything else is Other. A method is unstructured (no block or statement) at the first of: a head keyword outside
  parentheses not followed by `(`, a head whose `)` is not followed by `{`, an else or a case label not followed by
  `{`, nesting deeper than 64, more than 4,096 blocks, more than 8,192 statements. The SSIM Members line of a kept
  method then ends with `: N statements` (`: no statement` for none) and `, B blocks` when it holds blocks besides the
  body, or with `: unstructured: <reason> at line N` (lines count CR LF, LF and a lone CR each as one line end).
- **Retail** (Measured 2026-11-17 and 2026-11-18 by a census whose statement cut is its own, sharing no code with
  BMT; pinned by ShadowkeySimkinStatementsRetailTests): one method is unstructured, crypt1\brazier.s OnUse (`a head
  whose ) is not followed by { at line 20`; its four if heads on lines 20, 26, 32 and 38 are the only heads without a
  brace in the 4,243 kept methods, and it places none of its calls); one statement is unclosed, the AddStaticItem call
  of dstar_e\thief_convoasdf.s Init at line 4; 2,384 blocks are opened by a head (the census's 2,385 less the switch of
  the unstructured method, which the cut leaves without blocks); seven head keywords follow, with no `;` between, a
  statement that is a call assigned to a name, which ends before the keyword (all in crypt2\pedestal_entity.s OnUse);
  the deepest blocks stand at depth 10 with the body at 0 (two, in erthcave\skelosteeth.s Init); in the 499 scripts that hold an AddStaticItem or AddMenuItem call statement: 858 if, 448 else, 19 switch, 74
  case and 7 while blocks, 114 returns and 1,163 assignments (assigned calls included); 1,271 calls on a chain that
  starts with GetPlayer(), Level or GetOpener() are assigned to a bare name. What the game does with these statements
  is not read: nothing here evaluates a script. Not yet looked at in the app.

## Menus as records (since `1e8fafea3`)

- **Records.** One `SMNU` per menu script (ShadowkeyMenuRecords, through ShadowkeyRecordSource.Populate, after the
  script records): a script that adds an item (a receiver-less AddStaticItem or AddMenuItem call statement, closed and
  in no head, in a kept method), that a script names in OpenMenu, CreateMenu or SetPrevMenu (any receiver, in a head or
  not), or that calls MenuBackground, CreatePopupMenu, CreateMenu or SetPrevMenu or has a member named OnDisplay: BMT's
  rule, and the record's Basis says which hold. FormID domain 0x77, outside 0x48 to 0x4B, index the script's 24-bit
  name hash, so a menu and its script share an index; EditorID the script's plus `_Menu` (`almatheaconvo_s_Menu`). An
  EditorID of a string, script or menu record that equals another record's of the same load, ignoring case, stops the
  load (ShadowkeyRecordSource.CheckLaneEditorIds); the zone and pack records' 8 shared EditorIDs are left alone.
- **Names.** A menu name resolves by BMT's rule (ShadowkeyMenuNames): runs of `\` and `/` become one `\`, ASCII letters
  fold to lower case, `.s` is appended unless present, and the key is looked up in the script index; the game's rule
  is not read. Measured: 941 of 942 retail OpenMenu literals name a file; lothcav.s line 88's `lothna\\Entrance` does
  not.
- **Reading** (ShadowkeyMenuReader, over the blocks and statements the script records cut once per file; no second cut,
  nothing evaluated). A page is a kept method that adds an item; a variant is a block that directly holds an item and
  has no enclosing block that does (a body that holds one is the page's only variant). A variant's entries are its
  items and its effects in statement order: an effect is a return, a call statement whose chain starts with
  `GetPlayer()`, `Level` or `GetOpener()`, a call of Quit, QuitAndDestroyOpener, QueryDestroy, OpenMenu, CreateMenu,
  SetPrevMenu, ClearMenu or a member of the script (also through `self.`), or an assignment to a field of the player,
  the level or the opener; an assignment to a bare name, or a call assigned to one that calls none of those, is
  counted among the other statements. A ClearMenu before a variant's first item, in its block or an enclosing one, is
  the fact `no ClearMenu before` is about; any other ClearMenu, one in a block nested inside the variant included, is
  an effect. An item's text: its integer read as a 0-based stringtable.eng id (BMT's reading; the program is not
  read), its string literal, a bare name whose last assignment before the item (a call assigned to it included) is
  on the item's path and assigns one literal (inside a loop only when the loop assigns it nowhere else), or the
  expression as written. An item or effect is "after the return at line R" when a block inside its variant that
  closed before it holds that return, unless an if on the return's path has an else that holds the item. A choice's
  target: the member of that name, else of that name ignoring case, else a member BMT's reader keeps no method of (no
  body, a field), else `(no member of this name)` (289 retail targets are "Quit", 6 other names); what the game runs
  then is not read. Init is printed first (found without case), else OnDisplay, then every other kept method in file order;
  an unstructured method is named with its reason only.
- **Fields,** in this order: Script; Summary (`BMT's reading: N pages, V variants, I items, E effects; O other
  members`); Basis; Lines (per member its header, per variant `k, line L:` with its stored heads and `no ClearMenu
  before`, then its items in quotes or angle brackets, `> text -> target` for a choice, `! statement` for an effect,
  each with `(in if (...); ...; after the return at line R)` where it applies, and `(N other statements)`);
  Conditions (each variant's stored heads with their keyword lines); Items (`Member.k.n, line L: static|choice,
  string 179, then false -> Member (member, line L); no ClearMenu before`); CallsByName (every receiver-less call
  name with its count, `return` left out); Notes (later members, ids past the table, an else that follows no if,
  the bounds); Reading (the sentence that names every reading of BMT's). FULL: the first item text, else the path.
  Every line counts CR LF, LF and a lone CR each as one line end. No record is called a conversation: the scripts
  hold no such distinction (BMT's reading; the program is not read).
- **Bounds.** 1,024 members, 256 variants per member and 1,024 entries per variant read, then a note; Lines,
  Conditions and Items at most 65,536 characters each, cut at a line end with `... N more lines not shown`; a head
  longer than 2,048 characters is named by its length; the menu records of one install keep at most 8,388,608
  characters of those three fields, in key order, and from the first record that would pass it each of the three says
  so; CallsByName at most 256 names, Notes at most 64 lines.
- **Retail** (Measured 2026-11-17 and 2026-11-18 by census scripts that copy the reader's member walk and cut
  statements their own way, sharing no code with BMT; pinned by ShadowkeyMenuRecordsRetailTests): 517 `SMNU` (499 add
  items, 418 are named by a script, 38 call a marker or have an OnDisplay member; 18 add no item); 15,499 Shadowkey
  records in all, the sum 9,365 + 4,082 + 1,535 + 517 (Inferred: the census counts no total); 1,293 pages; 2,304
  choices, 2,009 of them to a member of the script; 3,824 static items, 57 with a string literal; 227 (record, member)
  pairs hold an item with no ClearMenu before it; the census places 26 items in the else of an if on a return's path,
  6 of them with that else inside their variant (the others' return lies outside their variant), and the test pins
  that none of the 26 reads as "after the return"; no retail record's text depends on the case of an outer if around
  the return; the EditorIDs and FormIDs are distinct from every other record's; no script is named only by a call in
  tokens BMT's reader skipped; the five files the reader refuses have no menu record.
- `list <application folder> -t SMNU` lists the menus with their first item text; `show <application folder>
  almatheaconvo_s_Menu --full` prints one whole (`show` cuts a value at 2,000 characters without `--full`). `diff`
  between two installs pairs menus by the hash of their script's path. The Records tab lists them under its generic
  group with the four letters as their kind (Inferred, not looked at). Not yet looked at in the app.
