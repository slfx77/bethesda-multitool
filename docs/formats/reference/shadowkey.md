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
  BMT's Simkin reader (ShadowkeySimkinScript.ParseText), and its record states what that
  reader made of it (and, since the point "Statements and blocks" below, each kept method's statements). Reader, one
  line: `BMT's reader: N methods kept; T tokens skipped`, then ` in R runs`, `; K
  tolerated` and `; see ReaderNotes (their line numbers count LF only)` where they apply; "kept" never stands without
  the tokens skipped, 0 included. A file whose walk found a member list but no method reads `BMT's reader: no method
  kept (the member list holds no method); ...`; only a file the walk did not read says `not read by BMT's reader:`
  and the reason (no `{`, the game's reader refuses the member list, or an input exceeds the reader's budget). Members, one line per
  member the walk met, in file order: `Name(p1, p2), line L` for a kept method, and for the others `: a later member of
  this name; BMT's reader keeps the first`, `Name, line L: no body; skipped`, `: its parameters run to the end of its
  member` or `: field`. Skipped, one line per run of tokens the walk passed over: `line(s) A[ to B], where: n tokens:
  preview`, where is `before the list`, `at member level` (`, all names` when every token is an identifier: a fact,
  not a reading as fields), `between a body and its ]`, `in a member with no body` or `after the list`; the preview
  is the first eight tokens (a string in quotes, a control character as `\x` and two hex digits), then ` ...`, cut to
  120 characters. ReaderNotes: the reader's own notes verbatim. Lines in Reader, Members and Skipped count CR LF, LF
  and a lone CR each as one line end (ShadowkeySimkinLines); the reader's own lines, and so ReaderNotes, count LF only:
  they differ in 163 files (Measured); the files that hold a lone CR are 6 CR only and 157 mixed. Bounds: 1,024 member lines, 256 skipped
  lines and 64 notes per record, then `... and N more`. A file past the reader's budget keeps its Source.
- **Retail** (independent census measured 2026-12-18, checked by ShadowkeyScriptReaderRetailTests). The first balanced
  root controls the member list. A member's data runs to its matching `]`, with nested brackets and backslash escapes
  counted before body tokenization. Three originals refuse the entire list. `crypt2\exit.s` and
  `dstar_e\thief_convoasdf.s` end inside a data run, and `raiders\blu_spider.s` has an unexpected `(` outside one.
  Five more scripts have no opening `{`. Records retains the authored source for all eight.
- The 1,535 originals yield 4,245 kept methods, five later declarations of an existing method, eight members with
  no method body, 620 fields, and 43 skipped runs across 37 scripts. `delfhide\blanden_grizzle.s` keeps `Init` and
  `OnHit`. The latter's data contains the text of `OnUse`, `OnKilled` and `OnDecay`. `crypt2\pedestal_entity.s`
  tolerates the incomplete `OnUse` body and retains `ClientShowCrystal1` through `ClientShowCrystal7` as distinct
  members. Member lines still account for lone CRs. For example, `crypt1\azra_zombie_q65.s` lists `Init` on line 2 and
  `OnKilled` on line 33.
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

Explore → Data → Dialogue reads the same parsed menu as the `SMNU` record. Select a script and a stored page to read
its lines, inspect its conditions and source statements, and follow choices with an exact local callback. A callback
with several guarded pages offers those pages for inspection. Native, dynamic and unresolved callbacks show their
stored target. Choices are menu captions, and the viewer leaves the speaker unassigned. The view displays the
authored conditions and actions without running the script.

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
- **Fields,** in this order: Script; Summary (`N pages, V variants, I items, E effects; O other
  members`); Basis; Lines (per member its header, per variant `k, line L:` with its stored heads and `no ClearMenu
  before`, then its items in quotes or angle brackets, `> text -> target` for a choice, `! statement` for an effect,
  each with `(in if (...); ...; after the return at line R)` where it applies, and `(N other statements)`);
  Conditions (each variant's stored heads with their keyword lines); Items (`Member.k.n, line L: static|choice,
  string 179, then false -> Member (member, line L); no ClearMenu before`); CallsByName (every receiver-less call
  name with its count, `return` left out); Notes (later members, ids past the table, an else that follows no if,
  the bounds). No field explains how the record was read (owner, 2026-12-07). A variant whose roll comparison cannot
  hold keeps its place among the others, and its condition ends with `(unreachable)`. FULL: the first item text, else
  the path.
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
- **Openers** (since `460aabd9a`, ShadowkeyMenuOpenings). Each menu record names who names it: every OpenMenu call
  (caller, member, line, the stored conditions around it, and the caller by fact: a zone's root script, a script with a
  menu record, the rows that load it), the SetUseText and SetName calls of each opener's Init with their texts (the
  arguments as BMT's reader holds them; an id read as a 0-based stringtable.eng id is BMT's reading; the program is not
  read), the rows by zone and `entities.txt`
  kind, the CreateMenu and SetPrevMenu namings, the one naming in tokens BMT's reader skipped
  (delfhide\blanden_grizzle.s line 44), and "named by no script". Openers stands after Basis; OpenedBy, OpenerNames,
  Where, AlsoNamedBy, NamedInSkippedTokens and NamedByNothing after Lines. Each script record lists its own naming
  calls (Opens, after ReaderNotes), resolved by the names rule above. Lists at most 256 lines and Where at most 64
  zones, then `... and N more` (Where: `... and N more zones`). Retail (Measured 2026-11-17 by a census whose member walk copies the reader's,
  sharing no code with it; pinned by ShadowkeyMenuOpenersRetailTests): 940 opening calls; lootmenu.s is opened by 176
  scripts; lothcav.s line 88 names no file; 99 menu records are named by no script (Inferred: 517 less the 418 named).
- **Conditions** (since `17be919a2`, ShadowkeyMenuConditions). Lines headers and suffixes print a head as BMT's short
  reading of its text where a rule reads it: an if, an else or a case as `when R` (adjacent ones joined into one with
  " and ", an "or" reading among several put in parentheses), a while as `repeated while R`; a for or a foreach, and any
  head no rule reads, keeps its stored form. Each Conditions line keeps the stored heads and ends with ` => ` and the
  parts its Lines header prints (without `no ClearMenu before`). The rules: C0 drops parentheses that wrap the whole
  head; C1 reads operands joined by and, or by or, at the top level (both words there, or an operand no rule reads,
  leave the head unread); C2 reads `GetPlayer().QuestSolved(N)` alone or against true or false (`quest N solved`,
  `quest N not solved`; likewise QuestAssigned and QuestCompleted), `GetPlayer().NAME`, `Level.NAME` and
  `GetOpener().NAME` compared with one number, name or string (`player NAME = 1`, NAME as written), the player's
  GetLevel and GetGold, `FindInventory("X")` and `GetOpener()` against null (`player has item "X"`, `has no opener`),
  not before an atom, and a parameter; C3 replaces a bare name only by its last assignment before the head, when that
  stands in a block around the head, assigns one literal or `Random(A, B)` (`random A to B`), and no loop around the
  head assigns the name again, else it prints `NAME (a bare name)`; C4 reads a case label L of `switch (E)` as E = L; C5
  reads an else as the negation of its if's reading (`not (head)` when its if has none), and never negates a loop.
  Operators: `=` (`==` printed `=`), `!=`, `<`, `>`, `<=` and `>=`, two adjacent punctuation characters being one
  operator; a head holding `!` alone, `&&` or `||` is not read. Bounds: a head of more than 512 tokens is not read, and
  a reading longer than 2,048 characters is none. A reading is not an evaluation: whether `=` compares in a head, how
  Simkin compares names and strings, and what Random's bounds are, are not read (the program is not read). Retail
  (Measured 2026-11-17 by the census whose member walk copies the reader's; pinned by
  ShadowkeyMenuConditionsRetailTests, adjusted for the game refusing `raiders\blu_spider.s`): the heads of kept
  methods hold `=` 1,505 times, `!=` 377, `<` 273, `>` 71, `<=`
  37, `>=` 11, and 92, or 41, not 79 (always lower case), and `==`, `!`, `&&` and `||` never; in the 499 scripts that
  add items `=` 581, `!=` 176, `<` 58, `>` 8, and 45, or 30, not 6; the heads of blocks hold `=` 1,501 times (Inferred:
  1,505 less the four `=` that, with no other operator, stand in the heads of the one method BMT's reader cuts into no
  blocks, crypt1\brazier.s OnUse, Measured 2026-12-03; a head continued across lines inside a statement was not
  searched). Inferred until the first real-data run by applying the rules to the files as read (2026-11-17, 2026-12-03);
  pinned by ShadowkeyMenuRecordsRetailTests and ShadowkeyMenuConditionsRetailTests: almatheaconvo.s's seven variants
  read `when player saved_EndGame = 1` and its quest calls, each else the negation of its if; lootmenu.s keeps four
  heads stored (they hold calls), reads their elses as `not (...)` and its loop's Item as a bare name (its last
  assignment before the loop is a call, and the loop assigns it again); delfhide\rescueconvo.s's rolls read `when random
  1 to 3 = 1` and on. How many heads no rule reads is printed by the retail test, not measured.
- `list <application folder> -t SMNU` lists the menus with their first item text; `show <application folder>
  almatheaconvo_s_Menu --full` prints one whole (`show` cuts a value at 2,000 characters without `--full`). `diff`
  between two installs pairs menus by the hash of their script's path. The Records tab lists them under its generic
  group with the four letters as their kind (Inferred, not looked at). Not yet looked at in the app.

## Entity definitions, shop products and sound lists as records (2026-12-02)

- **Entity definitions.** One `SDEF` per row of `entities.txt` (ShadowkeyDefinitionRecords, through
  ShadowkeyRecordSource.Populate; in the record order after the menu records, so every earlier family keeps its
  place): FormID domain 0x79, index the row's id (`0x790002BC` is id 700); EditorID `Entity` and the id in at least four
  digits (`Entity0700`); an id past 16,777,215 stops the load, refused rather than renumbered. Fields in this order: Id;
  ModelIndex; ModelFile, the global `models.txt` row's file; Kind; KindName, BMT's name of the kind, measured from the
  scripts each kind points at (ShadowkeyWorldLegend.KindName: 1 static prop, 2 monster or NPC, 3 loose item, 4 weapon,
  5 spell, 6 armor, 7 merchant, 8 loot container, 9 consumable, 10 trap, 11 door, 12 trapped door or chest, 14 spell
  upgrade scroll, 15 shield, 16 special weapon); Name, column 4 verbatim with its `!`; IsPlaceholder; ScriptFound, for
  a row that is not a placeholder only, whether the script index holds a file of that path (InitLevel never loads an
  `entities.txt` name, so this says only that the file exists); PlacementCount, the `.ent` rows of every zone naming
  the id (the id-1 start rows included); ZonesPlacing, `<stem> <rows>` per zone in visit order, when placed;
  ProductListed, when `products.dat` was read. FULL: the English name of the product of the same id, one line cut at
  60 characters, else Name. A placement's `SENT` record carries the matching `SDEF` FormID in the unsigned
  `DefinitionRecord` field when its stored entity id resolves. In the map and scene inspectors, **Definition record**
  shows both lookup keys. For example, azra placement 0 is `SENT 0x499B2000`, and its gryphon definition is
  `SDEF 0x79000055 (Entity0085)`.
- **Zone ambient requests.** The zone record’s `InitAmbient` field and the 3D terrain inspector’s **Ambient requests
  (Init)** row pair each authored `PlayAmbient`, `self.PlayAmbient` or `Level.PlayAmbient` call in the first exact `Init` with its own
  zone list. Each line gives the selected filename, call, and script location. Conditional calls and computed slots
  keep their uncertainty. In the retail application 19 zones select the listed Ogg. Crypt3 requests empty slot 74 while
  its list puts `battle3.ogg` at 70. Drgnfld requests empty slot 78 while `explore2.ogg` is at 72.
- **Shop products.** One `SPRD` per record of `products.dat` (LITTLE-endian; read only by ShadowkeyProductTable.Parse,
  given the English table's entry count, so a misaligned record stops the load): FormID domain 0x7A, index the
  product's id, which is the `entities.txt` id of what it sells; EditorID `Product` and the id in at least four digits
  (`Product0700`). Fields in this order: Id; Type and TypeName (key item, weapon, spell, armor, consumable); Cost;
  Rating (type-dependent: armor value, weapon damage min + max, a spell's SetRating, 0 for a consumable); ArmorSlot;
  NameStringId and Name, DescriptionStringId and Description (the `stringtable.eng` texts, when it holds the id);
  UsableBy (`all classes`, else the flagged classes in stored order); then, when `entities.txt` was read, EntityFound,
  and for a found row EntityName, EntityKind, EntityKindName and KindMatchesType. FULL: the English name, one line cut
  at 60 characters. The type-to-kind join is measured, not read from the program: key item lands on kind 3, weapon on
  4, spell on 5 and 14, armor on 6 and 15, consumable on 9 (ShadowkeyDefinitionRecords.KindsOf). The enum comment
  that read "1 -> weapon" was wrong: kind 1 is the 130 static props, never a product. Merchants pass their own price
  and quantity to AddProduct, which these records do not read.
- **Sound lists.** `<zone>_sounds.txt` and `menu_sounds.txt` (ShadowkeySoundList; plain text, no byte order): rows
  `slot name`, fields split at runs of white space, blank lines skipped, the slots contiguous from 0 (a gap or a repeat
  is refused rather than renumbered), at most 4,096 rows (more is refused rather than cut). `NULL.wav`, in any case, is
  an empty slot (BMT's reading: no such file ships); a name ending in `.ogg` is music (Inferred: 6r51.app holds `ogg`
  at 0xa6028 beside the row format `%d %s` at 0xa6018 and the pattern `%s\%s_sounds.txt` at 0xa6000; the music path and
  its fade are not read). A zone's list is read by its `.zon` stem, the menu's by the stem `menu` after the zones; a
  zone without a list is not counted as missing; a present list with a malformed row stops the load, as
  `entities.txt` does.
  - On the zone's `SZON`: SoundSlotsNamed (the rows naming a file); SoundList (`<slot> <name>` per such row);
    Music (the `.ogg` names); SoundsAbsent (the named rows whose file the install lacks at that path, case ignored).
  - One `SSND` per slot that some list names a file for: FormID domain 0x7B, index the slot; EditorID `Sound` and the
    slot in at least three digits (`Sound087`); FULL the name. Fields in this order: Slot; File; OtherNames (only when
    lists name the slot differently: each other name with its lists); Music; FileFound; LeafAtRoot (only for a name
    with a folder that is not found: whether a file of its file name sits in the application directory); ListsNaming
    and Lists (the stems, in visit order); PlaySoundCalls and PlaySoundScripts (`<path> line <L>` per call, at most 256,
    then `... and N more`).
  - On a script's `SSIM`, when it calls PlaySound: Sounds, before Source (or SourceOmitted; Noises, when there is
    one, stands between them), one line per call named exactly `PlaySound`, any receiver, among the calls BMT's Simkin
    reader keeps (comments dropped; a call in tokens the reader skipped is not seen): `line <L>: <call as written>: `
    then `slot N, <name>` (with ` (no such file in the install)` when absent), `slot N, NULL.wav in every list`,
    `slot N, past every list`, `slot N, no sound list read`, `no integer slot` (the first argument is not an integer
    literal), or each name with its lists in parentheses, joined by ` or `, when lists differ. Lines count CR LF, LF
    and a lone CR each as one line end.
  - What the game does with a slot (Read by a static reading of 6r51.app on 2026-12-03; file offsets; the records do
    not model it): the sound manager keeps 256 slots and fills them from `<name>_sounds.txt` in the application
    directory, the zone's name at level start (0x25134-0x2513c, read at 0x8eec-0x8f50) or `menu` on the menu paths
    (0x2718c-0x271a8); PlaySound plays a slot by number from that table and opens no list itself. `NULL.wav` fails to
    open, so its slot stays vacant, and a vacant slot starts nothing, with no fallback (0x88e0-0x8970). The file
    suffix selects the Ogg decoder; the zone scripts' PlayAmbient chooses the music slot (19 of the 21 select their
    list's Ogg; crypt3 asks for 74 and drgnfld for 78, both empty in their lists, while their Oggs sit at 70 and 72).
    twilite\steamsound.s's `PlaySound(65, 75, 1, 255)` is slot 65, volume 75, directional attenuation on and
    continuous repeat; every other call passes only the slot.
  - A creature's attack, death and hit slots are set by SetAttackNoise, SetDeathNoise and SetIsHitNoise, not by
    PlaySound: see "Creature noises in the records" below.
- **Retail** (Measured 2026-12-02 by reading `entities.txt` and the 22 lists row by row and by a text search of the
  `.s` files; pinned by ShadowkeyCatalogRecordsRetailTests): 735 `SDEF`: kinds 1 130, 2 176, 3 52, 4 83, 5 31, 6 89,
  7 9, 8 22, 9 58, 10 3, 11 60, 12 4, 14 7, 15 10, 16 1, 210 of them placeholders; their PlacementCount sums to 8,258,
  by kind as the 2026-10-08 placement census (no `.ent` row names a kind 4, 6, 9, 14, 15 or 16 row); 279 `SPRD`, every
  one landing on a row of its type's kinds (weapon 83 on kind 4; spell 31 on 5 and 7 on 14; armor 89 on 6 and 10 on
  15; consumable 58 on 9; key item 1 on 3), so every kind 4, 5, 6, 9, 14 and 15 row is a product. 22 lists of 102 rows
  (slots 0 to 101), 2,244 rows: 683 named, 1,561 `NULL.wav`; 49 slots hold 49 distinct names and no slot is named
  differently by two lists, so the slot space is install-wide and each list a residency mask over it (49 `SSND`).
  Exactly one `.ogg` a list: battle2 in 4 zone lists, battle3 in 3 and the menu's, explore2 3, explore3 5, explore4 6;
  battle4.ogg ships and no list names it. Six named WAVs are absent: coins_clinking (slot 60), pl_female_die (90),
  pl_male_die (93), pl_run (94), pl_walk (95) and pl_walk_wading (96); slot 41 names `Sounds\CreatureSound\sr_ishit.wav`
  (glaciercrawl and lothcav), absent at that path while sr_ishit.wav sits in the application directory; the other 37
  WAVs and 5 Oggs named are found, so each of the 38 WAVs is named by some list. Per zone 23 (dstar_w, erthcave,
  ffarena) to 41 (lothcav) named rows, 680 in all; the menu's names 3 (battle3.ogg, menuNEWxbx.wav, menu1.wav). 116
  PlaySound calls in 105 scripts (121 text matches less the 5 behind `//`), every first argument an integer literal:
  104 name a listed slot (87 pl_cast_powerup 65, 63 door_open 22, 57 cell_door_open 5, 62 door_close 5, 101 bag_rustle
  2, 66 lock_click_bad 2, 58 chest_close 1, 84 pl_cast_fire 1, 67 lock_click_good 1) and 12 a slot every list leaves
  empty (83 ten times: crypt2\controller.s 8, monsters\umbra_keth.s, spells\fear.s; 65 twilite\steamsound.s; 85
  fearfrst\obelisk_menu.s); none names an absent file (the only coins_clinking calls, four in buysell.s, are commented
  out). 16,562 Shadowkey records in all (Inferred: 15,499 + 735 + 279 + 49).
- `list <application folder> -t SDEF` (or `SPRD`, `SSND`) lists them; `show <application folder> Entity0700`,
  `Product0700` or `Sound087` prints one. The Records tab lists them under its generic group with the four letters as
  their kind (Inferred, not looked at). Not yet looked at in the app.
- **Product values and unplaced definitions** (Measured 2026-12-02 by an independent Python walk
  (TestOutput\mobile-20261111\SK-RECORDS-SHOP-SOUNDS\script-results\) of `products.dat`, `StringTable.eng`,
  `entities.txt` and the 21 `.ent` files, sharing no code with BMT; pinned by ShadowkeyCatalogRecordsRetailTests):
  product 700 is the record at index 165 in file order: type 4 (consumable), cost 4, rating 0, armor slot 0, name
  string 1613 `Bread`, description string 1615, all nine class flags, sold on the kind-9 row `items\bread.s`.
  Products per (type, kind of the row sold): (0, 3) 1, (1, 4) 83, (2, 5) 31, (2, 14) 7, (3, 6) 89, (3, 15) 10,
  (4, 9) 58; every product has a non-empty English name. The 21 `.ent` files hold 8,258 rows naming 307 distinct ids,
  every one an `entities.txt` id; 428 of the 735 rows are named by no `.ent` row (PlacementCount 0, no ZonesPlacing),
  by kind 1 35, 2 57, 3 43, 4 83, 5 30, 6 89, 7 0, 8 1, 9 58, 10 0, 11 13, 12 1, 14 7, 15 10, 16 1; id 1 has 42 rows,
  id 10 15 and id 85 4.
- Open: whether the 116 calls all sit in methods BMT's reader keeps (the text search counted them, the retail test pins
  them through the reader).

## Creature noises in the records (2026-12-03)

- **What the game does** (Read by a static reading of 6r51.app on 2026-12-03; file offsets, where an ARM address
  converts as address - 0x10000000 + 0x7c; the records do not model play): a `.ent` row becomes an entity when its
  id, read signed, is above 1 (id 1 is a player start; docs/formats/shadowkey-6r51-script-state-20261028.md section
  1). The `entities.txt` kind picks the class (factory 0x2aa90-0x2aae8): kind 2 builds a creature (constructor
  0x8165c), kind 7, the nine merchants, extends the same creature base (0x2ab58, 0x867d0), and kind 13 chains to it
  too (0x2ab34, 0x866dc), though no shipped row uses kind 13. The constructor gives each creature attack slot 3,
  death slot 4 and hit slot 5 (0x8173c-0x817a4). The script is the row's own 32-byte field at +40, loaded when its
  character two before the end is `.` (0x260c4-0x260e8); the `entities.txt` name is never loaded and there is no
  default script. Init runs once at zone load. SetAttackNoise, SetDeathNoise and SetIsHitNoise (command registry
  0x129ac-0x129e4; handlers 0x85c80-0x85cf8) store the low 16 bits of the interpreter's 32-bit integer;
  the event paths read that halfword signed (Read, stores 0x85c9c/0x85ccc/0x85cf8 and simkin.dll 0x125a4).
  The attack routine passes its signed slot unchanged, but the two sound requests skip -1; another attack branch
  requests literal slot 6 (Read, 0x83900, 0x83c70, 0x9650/0x95ac and 0x836f8). Death skips -1 and permits 0;
  hit requests only a positive slot (Read, 0x83e30-0x83e84, 0x81df8-0x81e48). A kind-13 creature skips its
  death sound regardless of the slot; one hit route also exits early, while others retain the ordinary gate
  (Read, 0x83db0-0x83dc8 and 0x81a98-0x81ac4). Which hit route an event takes remains unknown.
- **Names and arguments** (Read, native trie 0xdedc-0xe03c; simkin.dll exact member lookup and the three setter stores):
  native setter names fold ASCII A-Z only. The first method named exactly `Init` supplies the calls. A receiver
  written `self` addresses the creature in its own Init (Read, simkin.dll 0x1d37c-0x1d3b0, 0x5514-0x5594).
  BMT accepts this spelling and an omitted receiver. Treating `Self` as a different receiver is inferred from
  case-sensitive script names. Outside a control block, BMT folds an integer literal or a sum/difference of literals.
  For a signed 32-bit result it stores the low halfword: 32768 becomes -32768, -32769 becomes 32767, and 65535
  becomes -1 (Read, stores above). Conversion of a written value outside the interpreter's 32-bit range is unknown.
- **BMT's zone-load projection** (Read, ShadowkeyCreatureNoises): a created row of kind 2, 7 or 13 takes its own
  script field when the field passes the dot rule. A missing file supplies no script-defined Init (Read, loader
  0x61594-0x615b4, 0x89f84-0x89fc4; simkin.dll 0x1a204 and 0x1b190). A fresh creature retaining its constructor
  slots in this case is inferred. Five retail rows name a missing file, all kind 1, all teleporter.s (Measured).
  The last applicable Init call of each event decides its slot. An unevaluated last call leaves the slot unread.
  The placement's own list distinguishes an unread list, a slot past the list, a vacant row, and a file found
  or absent. Lines count CR LF, LF and a lone CR each as one line end.
- **On a creature's `SENT`** (last, after LockConditions when there is one): NoiseScript (the script loaded, or why
  none: `none: '<field>' fails the script rule ...`, `none: no file is named '<field>' ...`,
  `<path> (BMT's reader kept no Init, so the initial slots stay)`, `<path>: not read by BMT's reader (<reason>)`);
  AttackNoise, DeathNoise and HitNoise, each `slot <S> (<setter> at line <L> in Init` or `initial): ` and the outcome,
  else `not read: ...`.
- **On a zone's `SZON`** (when `entities.txt` was read; before Locks, Paths, PathPoints, StatePlacementRecords and
  MissingFiles): Creatures; when there is one, AttackNoises, DeathNoises and HitNoises (`<n> file found, <n> file
  absent, <n> vacant (NULL.wav), <n> past the list, <n> outside the 256 slots, <n> not requested, <n> no sound list,
  <n> not read; <n> set in Init, <n> initial`, the nonzero parts only) and NoiseScope, which names what is not
  covered.
- **On a `SSND`** (when `entities.txt` was read): AttackPlacements, DeathPlacements and HitPlacements (the creatures
  whose slot this is and whose zone list names a file there, found or absent) and CreatureNoises (`<event> in <zone>:
  <n> placements, <path> line <L>` or `initial`, `, file absent` when absent; at most 256, then `... and N more`).
- **On a script's `SSIM`**, when it calls a setter: Noises, after Sounds and before Source (or SourceOmitted):
  `line <L>: <call>: ` then the slot as for Sounds (over every list read, the menu's included), or
  `which the hit path does not request`, `which the attack sound request skips`, `which the death path skips`,
  `outside the game's 256 slots`,
  `not evaluated (<reason>)` or `not applied (in <member>, not Init)`; `; replaced at line <L2>` or
  `; line <L2> follows, not evaluated` when a later Init call writes the same event; at most 256, then
  `... and N more`.
- **Not covered, and the records say so** (NoiseScope and the outcome texts): creatures created after zone load;
  later writes by the game (0x3970c-0x39748 can set the hit slot to 5 or 91); a sound a slot keeps from an earlier
  list (the list loader keeps a slot that already holds a sound); whether an event happens and whether anything is
  heard; the result of requesting a slot outside 0-255 other than -1 is unknown. BMT can list setters in a method
  the game rejects, while it cannot list calls in tokens its own reader skips (Read, ShadowkeySimkinScript).
  The shipped grammar rejects an unbraced `if (x) SetAttackNoise(3);`; BMT sees it as unconditional (Measured,
  replay of the shipped parser tables and BMT's block walk). A malformed prefix yields no complete method;
  a trailing error can leave a completed method available (Read, simkin.dll parser). No retail setter-bearing
  Init had that method-grammar error (Measured, 211 bodies). The outer reader rejects raiders/blu_spider.s:
  its three listed setters never run and it has no placement (Measured, outer-parser replay and placement join).
- **Retail** (Measured 2026-12-03 by an independent census of the retail files, its 25 aggregate counts checked by a
  second walk sharing no code with BMT; pinned by ShadowkeyCatalogRecordsRetailTests, except the 329 overrides, the
  crypt2:272 row, the 14 archers and the literal form of the arguments; the 16,562 total by
  ShadowkeyRecordSourceRetailTests): 1,541 creature placements in 21 zones (1,532 kind 2, 9 kind 7); 1,539 load a
  script (250 distinct) and 2 (crypt1:435, crypt2:272) name `null` and keep 3, 4 and 5; 329 of them load another
  script than their `entities.txt` row names. The reader retains 589 setter calls in 210 scripts (209 attack,
  210 death and 170 hit), all receiver-less in Init, with literal integer arguments and none in a branch.

  | Event | Set in Init | Initial | File found | Vacant | Absent |
  | --- | ---: | ---: | ---: | ---: | ---: |
  | Attack | 1,425 | 116 | 1,508 | 33 | 0 |
  | Death | 1,426 | 115 | 1,360 | 181 | 0 |
  | Hit | 1,405 | 136 | 1,291 | 221 | 29 |

  The 29 are glaciercrawl's cavern_stinger, shadowray and snowray (hit slot 41, `Sounds\CreatureSound\sr_ishit.wav`).
  lothna\fortifyingcrystal.s writes hit twice (75 at line 16, then 11 at line 18); monsters\rogurin.s sets attack
  18000 at line 19 on no placed creature. Example: broken1's 14 Spire archers set attack 1, death 0 and hit 38 at
  lines 18-20 (barch_firebow.wav, barch_dies.wav, sarch_ishit.wav). No record is added: 16,562 Shadowkey records.

### Menu records and the retail script host

**Read in 6r51.app and simkin.dll.** Selecting a menu item calls its stored method name on the current menu with no script arguments. Native menu methods are tried first and ignore ASCII letter case. Script members match the exact spelling and the first declaration wins. A third-argument object stays with the selected item. Ordinary Quit closes this menu and returns to the script. QuitToMenu requests a UI transition and ActuallySaveGame requests a save. **Measured in the retail scripts:** 292 of 2,304 choices name one of these three native methods.

**Read in the retail loader.** An entity opens the shared in-game menu with itself as opener. Opening another page from that menu clears its items and selection, passes a null opener, calls Init with no arguments and then calls OnDisplay. A registered screen can instead select an existing named screen. The loader appends .s to the decoded name, including a name that already ends in .s. **Measured:** two such names request files absent from this install. Device handling is unknown. An ordinary Back press that reaches the menu uses its stored filename up to the first dot, in the original case, followed by Back.

**Read in the retail random handlers.** The result depends on the receiving object. For the menu the divisor is the second argument minus the first minus one. For an entity, including an explicit player call, it is the second minus the first plus one. The game adds the remainder of its nonnegative random value to the first argument. **Inferred from the calls and these formulas:** the rescue script on its ordinary menu route assigns 1 for Random(1,3) and the pit-fan menu can produce 1 through 6 for Random(1,8). The records retain each written condition and mark a proven fixed or unreachable comparison on its identified route.

**Read in the retail handlers.** Quest assignment, completion and solution are separate states. The journal needs an assigned, incomplete quest and an objective string. Keypad markup expands using the current binding where a script calls ParseActionText. SetUseText supplies a HUD interaction label for the targeted entity. An ordinary close can return to later script statements. Which close routes notify an entity through MenuClosed, and which key reaches OnRightSoftKey, remain unknown.

**Read in the retail Simkin parser and measured against the scripts.** A fault inside the root discards the member tree. A closing root ends the read, leaving subsequent text outside the tree. BMT displays the source it can read, including in scripts where the game obtains no root.

## The model pack in Explore > Assets (2026-12-15)

- `models.huge` is one file with a list of slots beside the preview; the Frame and Skin boxes choose what one slot
  shows. The picture is one frame, with no clip (the sequence speed below is read since 2026-12-18; the preview
  still shows one frame).
- 33 of the 226 records hold more than one frame (3,381 frames, 126 skins together), and every one of the 23 models
  that the 176 creature rows (kind 2) and the 9 merchant rows (kind 7) of `entities.txt` name is among them. Until
  2026-12-15 the preview refused a record with more than one frame, so it showed no creature and no merchant at all.
- Checked by ShadowkeyAnimatedPreviewRetailTests: the positions of every frame and the pixels of every skin against a
  script of its own over the pack bytes; frame 0 in place of the chosen frame fails on all 33.
- The slots name models, not creatures: which skin a creature wears is set by its script (SetSkin, see the script
  state above), and a body is shown without the sword, mace, dagger, bow and ax records that share its frame table.

## Mesh clip timing (read from 6r51.app 2026-12-18)

- Starting a sequence turns its rate into a speed S in 1/256 frame per second (0x100655A8): rate 10 takes 0xF00,
  any other rate r (a signed 16-bit word) 15 x trunc(r x 65536 / 2560), kept to 16 bits (a halfword at entity +0x80).
  Every update adds (dt x S) >> 8 to the 8.8 frame at +0x70 (0x10065438), dt = (ms x 256) / 1000 clamped to 4..64
  (0x10069CAC; the clock's unit is inferred from those constants). So a clip plays S / 256 frames per second, a little
  slower in the game because each update's dt is truncated. Rate 10 is 15 frames per second, rate 3 4.45, rate 1 1.46.
  Until 2026-12-18 BMT read the rate itself as frames per second, about 1.5 times too slow.
- The pack's 304 sequences use rates 1 to 29 (186 at rate 1, 94 at rate 10); none wraps the 16 bits or reaches speed
  0, and no sequence ends past frame 200. Rate 1 has no special case: argonian.bin's sequences 7 and 8 take 10.9 s and
  15.0 s a pass. BMT refuses a sequence whose speed is 0 (rate 0, or 2560 and its kin) as invalid data.
- The drawer shows the whole frame (+0x70 >> 8) and never blends two (0x10056EB0): Step. Loop or once is the caller's
  choice per play through the loop byte +0x6D: -1 loops, N plays N passes then starts the next sequence, 127 (death)
  runs to the end and holds the last frame (0x10067A7C sets the frame to end - 1 and the byte to 127 again).
  PlayAnimation with fewer than three arguments loops; the walk and idle loop; a swing plays once, then idle. BMT's
  clips declare no loop.
- An NPC's attached weapon (SetAttachedWeapon) is drawn by a temporary entity that copies the NPC's place, angles,
  scale and whole animation block, so body and weapon show the same frame (0x10083490); the weapon draws skin 0.
- BMT: ShadowkeyMeshModelAnimation.Speed and KeyTime (key i at fl32(256 i) / fl32(S)), the timing
  ReverseEngineered; the oracle `tools/scripts/gate2/shadowkey_cover.py` (sequence_speed) and
  `cut2-shadowkey-expectations.jsonl` follow the same rule.

### Clip calls in the retail scripts (measured 2026-12-18)

- **Calls** (Measured over the 1,535 `.s` with the gate-2 model of BMT's script reader, refused files included):
  PlayAnimation 24, all in Init, 23 with one argument (sequence 8 eleven times, 0 ten, 7 twice), so looping;
  dstar_e\dead_citizen.s line 10 `PlayAnimation(6, 127, 0)` plays sequence 6 once and holds its last frame (the 127 rule
  above; Inferred). PlayAnimationOffset 285, SetIdleAnimation 311, SetWalkAnimation 306, SetSwingAnimation 307,
  SetDeathAnimation 308, StopAnimating 1, SetAttachedWeapon 91 (values 222 to 226 only), SetWeaponAttach 0 calls.

## How the game reads a script file (emulated 2026-12-18)

- **The root ends the read** (Emulated: simkin.dll's reader, ordinal 211, under Unicorn through 6r51.app's stubs
  SIMKIN#80 and #211 as called at 0x1006DA0C and 0x1006DA1C, on 17 retail and 8 synthetic files). It returns when the
  root's closing `}` closes and ignores the rest: a stray `}`, a member, a second root, an `@` or an unclosed `[` after
  the root change nothing (arat.s, spider.s and monsters\azra_rat.s, a second `}` after the root, read whole). A file
  with no `{` gets a root labelled with its first token, no member, no error (delfhide\chest_warpaint.s,
  lockeddoor_10.s, lockeddoor_5.s: root `//`).
- **Faults and data runs** (Read in the simkin pseudocode; Emulated). A fault inside the root refuses the whole file:
  null, state 4 and an error record naming the file. Faults: outside brackets a character other than a letter, digit,
  white space or one of `- : / . _ \ ~ [ { }`; the file ending inside an open `[` or `{`. A `[` opens a data run that
  ends at the `]` bringing the bracket depth back to zero (a backslash takes the next character literally), so an
  unclosed `[` swallows the members after it. Lines count LF only; a missing file gives an empty tree.
- **Calls** (Read, 0x1006144C and simkin 0x1001C80C): the game attaches the tree unchecked; a call by name finding no
  member (a null tree included) returns 0 with no error, and a member holding `(`, `)` and `{` in order answers 1 even
  when its body does not parse.
- **Census** (Measured over the 1,535 retail scripts with the rule above, against the gate-2 model of BMT's reader as it
  stood; a method here is a member whose data starts with `(`): 1,524 give BMT's methods, 3 are refused, 8 differ.
  Refused (Emulated null, so none of their methods runs): crypt2\exit.s and dstar_e\thief_convoasdf.s (the file ends
  inside a `[`; BMT tolerated both, keeping Init), raiders\blu_spider.s (a `(` outside brackets, line 42; BMT kept Init
  and OnDetect). Member-walk differences (Emulated): delfhide\blanden_grizzle.s, game Init and OnHit (OnHit's `[`
  swallows OnUse, OnKilled and OnDecay), BMT also OnKilled; crypt2\pedestal_entity.s, game also ClientShowCrystal1 to 7,
  lost by BMT after its tolerated missing `]`. The other six hold a member whose data starts with `(` but has no body
  once comments are dropped: five commented out line by line under a label such as `//OnDetect`, which no call names,
  and raiders\shadowloot.s MenuQuit, written `MenuQuit[();` with a `;` before its `{` (what the game does when it is
  called is not read). A name declared twice keeps both members (which one a call reaches is not read).
- **BMT:** ShadowkeySimkinScript follows this rule (2026-12-18), and so does the gate-2 oracle
  (tools/scripts/gate2/shadowkey_simkin.py): the three refused files are not read, and a commented-out member is listed
  with no body.

## Entity kinds and their object classes (read 2026-12-18)

The factory 0x1002AA14 (game object table slot +0x18) runs the kind's constructor; the class is the table only that
constructor stores; its record is the writer at +0x130, saved when the predicate at +0x104 holds (Read; kind names
ShadowkeyWorldLegend.KindName).

| Kind | Class (table) | Saved record (writer) |
| --- | --- | --- |
| 0 (no retail row) and any unlisted kind | Entity (0x100FF2E0) | Entity 0x10066614 |
| 1 static prop | StaticEntity (0x100FBF80) | none (predicate false) |
| 2 monster or NPC, 7 merchant | NPC (0x100FE2B8; 0x100FFAF4) | NPC 0x10086514, while byte +0x1E4 is 0 |
| 3 loose item, 6 armor, 9 consumable, 15 shield | DragonStarItem (0x100FC784), DragonStarArmor (0x100FCB74), DragonStarConsumable (0x100FDA5C), DragonStarShield (0x100FD4D8) | DragonStarItem 0x1002ED3C |
| 4 weapon, 16 special weapon | DragonStarWeapon (0x100FD65C; 0x100FDC9C) | DragonStarWeapon 0x1002EAA0 |
| 5 spell, 14 spell upgrade scroll | DragonStarSpell (0x100FCD4C; 0x100FD344) | DragonStarSpell 0x10047584 |
| 8 loot container | Container (0x100FFF90) | Container 0x10028A60 |
| 10 trap | `Actor` (0x100FE62C, not the plain Actor table 0x100FE898) | Actor 0x10005164 |
| 11 door | DragonStarDoor (0x100FC620) | ModelEntity 0x10067DB0 |
| 12 trapped door or chest | DragonStarTrap (0x100FC974) | Container 0x10028A60 |
| 13 (no retail row) | MPNPC (0x100FEE0C) | none (predicate false) |

- **Not saved:** kinds 1 and 13, and an NPC (kind 2 or 7) whose byte +0x1E4 is set (0x10086F70; Read). No retail row has
  kind 0 or 13 (Measured 2026-12-02, above).
- **The kind is `entities.txt` column 3** (Emulated): the game's loader 0x10068854 filled the template table (world
  +0xBE34), its lookup 0x1008C1CC gave (id, column 2, column 3, name) for all 735 rows with 0 differing, and a load
  called the factory with (kind, id) (2, 89) and (8, 21); with row 89 made kind 8 it got (8, 89) and the read faulted. A
  save stores no kind. Kinds 0, 2, 3, 4, 5, 6, 8, 9 and 15 were built under emulation; the other rows are Read only.

## Zone map cell byte 1 (measured 2026-12-18)

- **A movement layer** (Read, by search): copied verbatim to memory (0x1001B964), never read by the zone renderer
  0x100166C8 or the corner light 0x1005D784. Counts (Measured on the 21 retail `.zmp` as stored, before load-time
  stamps): 58,739 cells carry a bit; 0x01, 0x08, 0x10 and 0x80 are on none (byte 0 bit 0x80, never tested, is on 477 in
  11 zones).
- **0x04 blocks movement:** 40,517 cells, all 21 zones: the move test 0x10000AB8 refuses the cell and the rays
  0x100182D0 and 0x1005F928 stop on it; it is also set at load under each solid entity (0x10066204; `models.txt` column
  2 the solid flag, columns 3 and 4 the half extents) and by SetPassable, SetCellBlocking, UnlockZone and LockZone
  (Read).
- **0x20 lethal floor:** 13,064 cells in six zones (fearfrst 9,859, erthcave 1,681, broken2 588, lothcav 433, delfhide
  324, ffarena 179): at or below the deck-aware floor the tick 0x10000498 calls the entity's stats slot +0x10 with its
  whole current health, for an NPC a thunk (0x100A4320) to its hit routine 0x10081844 (Read); pits: Inferred.
- **0x40 NPC barrier:** 6,242 cells in 13 zones (fearfrst 2,542, lothcav 1,522, delfhide 1,000, erthcave 694, nine with
  fewer): blocks only entities whose IsNPC (slot +0xE4) is true (0x10000AB8; Read).
- **0x02 deck:** 1,921 cells, dstar_w 1,723 and glaciercrawl 198: the floor 0x1001BEAC is the ceiling height when the
  ceiling is usable and at or below z + 0x180 (Read); a bridge or upper deck (Inferred).
- **BMT:** ShadowkeyMapCell.Flags2's doc ("Not read by the zone draw path; never holds a bit outside 0x02/0x04/0x20/0x40
  on retail") holds; ShadowkeyWorldInspection reads only `Flags2 & 0x02`, for its "deck cells not modeled" note; nothing
  applies 0x04, 0x20 or 0x40 (Read).

## Save file layout (read and emulated 2026-12-18)

- **Files** (Read; Emulated, which wins where they differ): `current.sav` in `c:\system\apps\6R51\` is rewritten on
  every save, autosave and zone change and read on load and zone entry; `game00.sav` to `game03.sav` are its byte copies
  (autosave: slot 0). All values little-endian and byte-packed, nothing compressed; slot names and times are kept only
  in memory.
- **BigFile** (Read; Emulated): u32 the total length (empty: `04 00 00 00`; a mismatch opens SaveGameCorrupted), s32 the
  member count, per member an s16 name length (strlen + 1), the name and its NUL, an s32 offset counted from file byte 4
  and an s32 size, then the members unpadded; a change rebuilds the file through `tmp.big`. Members: `character.dat`,
  the player's record (DragonStarPlayer 0x10043308: a UTF-16 string, the name (Inferred), the stats, the Camera, Actor
  with carried items, Container, ModelEntity and Entity records, quick slots, the 18 native `saved_` quest integers),
  and one `<zone>.dat` per zone saved in or left.
- **`<zone>.dat`** (Read; Emulated): the DragonStarLevel record (0x1002FA5C): s32 width, s32 height, (w x h) >> 3 bytes
  of a one-bit-per-cell map, raw32 +0x460, u16 +0x468, u16 +0x478; the Level record (0x10071AC4): u16 world +0x12618,
  the level's script variables, 0xFF, s32 +0x428, six s32, an s16 count and that many (x, y, value) triples that restore
  cell byte 1; then per saved entity but the player u8 1, its s16 template id and its class's record; u8 0 ends the
  list; u8 world +0xBE0E. A script variable (u8 1, wide name, wide value) is each direct child of the script tree whose
  value holds no `{`, `saved_` or not, in tree order (Emulated).
- **Template id = `entities.txt` id** (Emulated): the zone writer put 89 and 21 before a monsters\Azra.s NPC and a
  !footlocker chest; the load rebuilt each through the factory with its row's column 3 and consumed the member exactly
  (448 of 448 bytes).
- **Corrections** (Emulated: a round trip of 187 fields, 0 differing, without the readers 168 of 178): the zone member
  starts with DragonStarLevel's record, not the base Level's; the Entity string at +0xE2 is the SCRIPT the load reopens,
  not the model; container entries come back REVERSED; quick slots are compacted on load and the equipped items restored
  by position, so a gap loses one; level +0x428 reads back 0 (Read, 0x10072410). Neither reader checks its member's end.
- **Not proven:** no save from real play has been read (a save from EKA2L1 is the stated final check); kinds 1, 7, 10 to
  14 and 16 never built; no load through `current.sav` and the BigFile reader (members read as captured); no script code
  after the load (Init patched to return 0); the file system and some world fields were stand-ins. A Python prototype
  parses every harness member to its end.

## N-Gage save files

Open `current.sav` or a `game00.sav`–`game03.sav` slot in Explore Records, or run `save decode <slot.sav>`.
`save reports <slot.sav>` writes the same fields to a report. `--game <Shadowkey install>` supplies the matching
`entities.txt` when the save sits outside the game folder. Explore reads that table beside a directly opened slot,
and lists recognized saves from the game folder.

The BigFile directory gives the archive's exact length and the start and length of each payload. Stored offsets
are relative to byte four. The player payload is `character.dat`. A save can also contain separate `*.dat` members
for zones. Reports show the player name and current zone, inventory and quick slots, the 18 native quest values,
script variables, and each saved zone's dimensions and objects. The template table provides object record layouts,
which have no size or type field in the save itself. An unavailable template leaves the readable character or zone
header visible with an explanation. Numeric stats whose meanings are unverified are reported in stored order.
Each object names its script file (the Entity +0xE2 string, labelled "script", never "model"), and container entries
are listed in the order the game restores them: the last stored entry first.

Qualification covers synthetic saves and state serialized by the game writers under emulation. A save from a played
N-Gage session still needs verification.
