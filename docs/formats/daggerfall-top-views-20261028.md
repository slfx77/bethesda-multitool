# Daggerfall textured top views: towns and dungeons (2026-10-28)

Scope: the 2D maps of Daggerfall's exterior (town) and dungeon world entries in BMT's Explore > Maps, and the
`classic map export --world-entry` route that writes the same pictures. Design, evidence and review:
`TestOutput/daggerfall-top-views-20261027/` (DESIGN.md; towns/, dungeons/, integration/ investigators; verify/ the
binding verifier; review/design/ the design review). Labels: Read (code or doc), Measured (a script over retail data),
Inferred, Assumed. Only the verifier's CONFIRMED claims are stated as facts.

## 1. What FALL.EXE draws, and what BMT draws instead

FALL.EXE draws no textured top view of anything. From above it draws its town automap (the 26-byte table through
PAL.RAW, where record header byte 105 is in {0,1,2,3,5,6,8};
`docs/formats/arena-daggerfall-automap-colors-20261014.md`) and, in dungeons, its own dungeon automap (fog, the AMF
file), whose presentation is NOT read.

BMT's top view is, by construction, the up-facing front of the very scene document its 3D view draws (owner decision
2026-10-14: a 2D map shows the picture the 3D view draws, with the game's own automap colors as another layer). Its
fidelity is the 3D scene's (RE-26, RE-30 and RE-31 placement) plus the presentation rules below. The town automap
stays a layer, hidden under the top view (owner call O-1); a dungeon's storey slices are a presentation choice measured
on the data, not an engine rule.

## 2. Towns (exterior entries)

- Scene (Read): `DaggerfallExteriorSceneBuilder.Build`'s own document, one instance per resolved slot, key
  `DaggerfallWorldIds.BlockModel(entry, climate, groundShifted)`, placed by `DaggerfallExteriorFrame.BlockTransform`;
  map (x, y) = document (x, z) / 256. The block keys are read whole (ground, scenery roots, models).
- Flats (since `efa8b3c6f`): drawn as their sprites laid flat (`DaggerfallTopViewFlats.Lay`, through the option
  `TopDownBuildOptions.LayBillboard`): FALL.EXE's pitch-only flat matrix taken to a camera pitched straight down, which
  the engine never shows (an extrapolation of its rule, not a measured picture), at the game's size and at the height of
  the sprite's top. Before, a town's top view showed no flat at all, not even a marker. Measured on the Steam install
  (DF-FLATS-TOP-VIEWS measure/): GRVEAL00.RMB's six TEXTURE.210 record 6 lamps, 16 x 94 at scale 0; TVRNGS04.RMB's
  TEXTURE.301 record 2, 21 x 68 at ScaleX 128, drawn 31.5 x 102.
- Rows (Measured, verifier v02): row 0 is south. FALL.EXE's composed automap placed by the RE-30 rule registers with the
  top view's model coverage at 0.9449 / 0.9452 / 0.9259 (Daggerfall, Wayrest, Arkbridge; Sentinel 0.9884); near
  misses: rows not inverted 0.377, each block's automap flipped 0.450, transposed 0.503, one automap pixel east 0.844.
  The automap's content sits 32 units south-east of the geometry in three towns (not Sentinel); the overlay is never
  moved.
- Winding (Measured, towns-9): every placed plane stores its corners right-handed about its authored normal (35,091 /
  30,403 / 2,334 / 21,352 town planes, reversed 0), so fronts only.
- North-row stamp (Measured, V-1 and V-2): it reaches the top view through the key. Daggerfall city's north block row
  draws 95 ground tiles (195 with the stamp ignored); the composed walled capitals draw 9,889 of 16,384 tiles (6,495
  holes), equal to the runtime capture's resident tiles; Arkbridge 1,024 of 1,024.
- Holes (Measured, integration-6): tile 0xFF or record (t & 0x3F) >= 0x38 is left to the terrain (235,520 tiles over
  the 920 RMBs, 5,383 holes, all 0xFF). The exterior entry has no terrain, so they are transparent (its wilderness entry
  draws the terrain).
- Ground archive (Measured, v05): Daggerfall, Wayrest, Arkbridge 303 at the default moment (winter, class 5), Sentinel
  002. Model texture variants stay at weather 0; roof snow on day 363 is Open.
- Ladder: the map's default frame (the grid padded by 256), 64 pixels a 256-unit ground tile (0.25 pixel a block unit)
  down to 1. The ground's corners lie one unit south of the block square, so tile edges sit a quarter pixel inside the
  finest rows (sampling exact, edges not pixel-aligned). The largest model spill past the grid is Arkbridge's 16 units.

## 3. Dungeons

- Scene (Read): `DaggerfallDungeonSceneBuilder.Build`'s own document, one identity instance of the composed geometry in
  `DaggerfallWorldFrame.DungeonCoordinates`, the frame `DungeonPoint` and `BlockBounds` share (RE-26). No retail
  statistic discriminates the grid's orientation (edge IoU rule 0.2473, x flipped 0.2473, z flipped 0.2458, transposed
  0.2453), so the registration test is synthetic.
- Fronts only (Measured, dungeons-3): the top is an interior floor under a ceiling on 98.54% of the area
  (use-weighted); with both sides a ceiling's back is the top on 97.56 / 99.96 / 97.37% (Privateer's Hold, Tower
  Kingsley, Scourg Barrow).
- Overlap and lattice (Measured, dungeons-4 and -5): 31.17% of the covered area hides another floor more than 64 below;
  floors lie on a 256-unit storey lattice (94.0%; 128: 96.9%; near misses 192 21.0%, 512 52.6%, offset by 128 2.9%).
- Slices (BMT's presentation): "All", plus slice k = what lies strictly below 256 (k + 1) - 0.5 block units
  (`TopDownSurfaceSet.Below`; straddling triangles clipped, attributes interpolated linearly, exact because the projection
  is affine). Slices at that lattice recover nearly every floor (98.30% at 256 k + 255, 99.22% at 256 k + 0.5; one view
  67.94%). The storeys offered come from the heights of the model objects the 3D default draws, floor(height / 256),
  from the lowest minus one to the highest (plus the start's), at most 64.
- Default: the start marker's storey (dungeons-7: 6, 2, 7 in the three dungeons; strictly intermediate in 3,658 of 4,232
  dungeons), "All" without a start marker (the block-center fallback says nothing about a storey).
- Editor set (Measured, dungeons-8): the models FALL.EXE never loads or deletes cover no pixel center from above in the
  three dungeons; kept hidden as in 3D.
- Flats (since `efa8b3c6f`): laid flat at the same size, but at the flat's stored point
  (`DaggerfallTopViewFlats.LayAtStoredPoint`), the Objects dot's height (N0000000.RDB's TEXTURE.210 record 19: 41 x 93,
  lift 46, so the point is the sprite's center within a unit); a flat shows in the slice of that point's storey, which
  differs from its floor's storey for 175 of the 7,763 non-editor retail placements (2.25%; 369, 4.75%, at the sprite's
  top; TestOutput/matrix-plan-20261116/DF-FLATS-TOP-VIEWS/review/slice_options.py); the Objects layer's dot sits on the
  sprite's bottom edge. Before, a dungeon's flats were dots in its Objects layer only.
- Ladder: the block squares padded by 512 (the largest overhang is 256, S0000005 west), 128 pixels a 256-unit cell down
  to 1 (0.5 pixel a block unit, an approximation).

## 4. Failure

A model that does not load leaves its instance out of the set with a census entry; the tile source refuses such a set,
so the whole top-view layer shows as failed with the reasons (the map's other layers still draw), and the CLI refuses it
the same way.

## 5. Open

Roof snow on day 363 (sub_145CD's snow term); first-tile time and memory on the largest towns and a full storey sweep on
Scourg Barrow (G1); image-hash pins (an independent reference renderer); FALL.EXE's dungeon automap presentation;
whether FALL.EXE's camera pitch can reach a right angle (the laid flats extrapolate its flat matrix to it; not read);
animated flats show frame 0.
