# Oblivion PSP zones: one scene instance per placed object, and the textured top view (2026-10-28)

Package psp-map-and-picking. Sources: the design and its evidence under TestOutput/psp-map-and-picking-20261027/
(DESIGN.md; instances/REPORT.txt and top-view/REPORT.txt, the investigators; verify/VERDICT.txt, the binding verifier:
only its CONFIRMED claims are facts here; review/design/findings.json, the design review) and the staging census
(stage/scripts/s_ceiling.py over the verifier's own pack, world and clump readers; stage/out/ceiling_BUILD.json).
Labels: Read, Emulated, Measured, Inferred, Assumed. No RE was run: every placement, transform and texture binding is
already read by BMT (docs/formats/oblivion-psp-placed-objects-20261019.md).

## 1. What the game does

The PSP game has no 2D map; the owner's rule is that the 2D map paints what the 3D view draws. In 3D each drawn-class
entity attaches a CLONE of its model (0x42A74) and its activation adds it to the zone world (0x429AC -> 0x42944 ->
RpWorldAddClump 0x1E72A0; OblivionPspPlacementRules): one object per entity (Read). Its RwMatrix (system command 1) is
its placement E.

## 2. The scene BMT builds [Read for the inputs; the split is exact by construction]

- **Instance 0**: the render world and the sky domes, model key `oblivion-psp/zone/<key>/world`, element
  `GeometryElement` (0x4000000000000000), the identity.
- **One instance per drawn placement** whose model reads, in entity order, hidden ones included: element identity the
  entity marker's (`OblivionPspWorldLegend.Element(ordinal)`; the ordinal never equals the placement index, Measured),
  transform E (the stored fourth column is (0, 0, 0, 0) on 1,448 of 1,448 placements of 2007-1-31 and is forced to
  (0, 0, 0, 1)), local bounds the box around the drawn atomics' model-space spheres (framing only), no state flag.
- **Documents.** A placement's document holds one root node at the identity with its drawn atomics as children at Lc, so
  the composed world is Lc x I x E = Lc x E, what the whole-zone document draws; the vertex colors are baked from the
  atomic's world as read, never from the root. A placement any of whose drawn atomics' geometry carries 0x20 owns its
  document (`.../entity/<ordinal>`: its colors depend on E); every other shares the document of its resource GUID,
  hidden state and ceiling membership (`.../model/<GUID N>[/hidden][/ceiling]`): exact, since an unlit vertex color is
  material x prelit and never reads E. The bare zone key stays the whole-zone document (export, tools, tests).
- **Hidden at load**: the part puts every node in the default-off `scene.editor` set (owner call 7.3), toggled in Layers;
  the marker stays an ordinary marker and its Inspection names the hidden state.
- **Diagnostics and native rows**: the world part carries the whole-zone document's diagnostics, in its order (one tally
  over every placement, then the domes), the world's native rows and the placed objects' node-free summary row
  (`bmt.oblivionpsp.objects`, with its approximation and fidelity lists); the placement and atomic pages stay in the
  whole-zone document. The part documents carry neither.

Retail (Measured: the verifier's census, and the staging census for the keys):

| build | instances | largest zone | hidden | model keys | largest zone's keys |
|---|---|---|---|---|---|
| 2006-6-9 | 58 | 42 | 0 | 21 | 11 |
| 2006-11-21 | 1,017 | 146 | 0 | 343 | 31 |
| 2007-1-11 | 1,465 | 146 | 0 | 450 | 32 |
| 2007-1-31 | 1,520 | 146 | 22 | 495 | 41 |
| 2007-2-1 | 1,520 | 146 | 22 | 495 | 41 |
| 2007-4-27 | 151 | 118 | 40 | 66 | 33 |

## 3. Sky-dome models held by ordinary placements: the ceilings set

Sky-dome MODELS held by `CSceneObject` placements (not `CSkyDome`) are drawn at E in 3D, as the game adds them to the
world. Their up-facing fronts would paint 3.6 to 29.2 times the footprint in the top view (Anticlere_1: 3,313,946 of
3,893,248 canvas pixels; verifier V-1). They join the default-on `scene.ceilings` set, which the top view hides; they
stay selectable in 3D (owner call 7.2).

Membership (owner call 7.2, the fallback (c) chosen by the census, design review M-2): a drawn atomic's material names a
texture containing "sky", ASCII case folded. Inferred (the game knows no ceiling). Census over the six builds:

| build | "sky" texture (the rule) | enclosure rule (rejected) | resource name "skydome" (rejected) |
|---|---|---|---|
| 2006-6-9 | 0 | 0 | 0 |
| 2006-11-21 | 24 | 24 | 2 |
| 2007-1-11 | 22 | 19 | 0 |
| 2007-1-31 | 23 | 20 | 0 |
| 2007-2-1 | 23 | 20 | 0 |
| 2007-4-27 | 0 | 0 | 0 |

- The design's enclosure rule (the drawn atomics' world bounding spheres together contain the eight corners of the world
  box) selects a strict subset: it misses the 2007 builds' RhaltaOb_6 50, RhaltaOb_7 77 and RhaltaOb_8 66 cloud layers,
  which sit above the ground (their lowest vertex 79.4, 33.8 and 79.2 units up). Its decisions are robust (the selected
  pass the farthest corner by at least 10.01 units, the rejected fail by at least 14.39), so the misses are the rule's,
  not rounding's. A variant over the box's four top corners selects 22 of 23 (it misses RhaltaOb_6 50).
- The resource-name oracle the design named finds 2 placements in 2006-11-21 and none elsewhere: the model resources are
  unnamed. The texture rule restricted to drawn atomics equals the same rule over every atomic in every build.
- Because the ceilings set holds RhaltaOb_7 77 (Skydome_1_clouds, CULLNONE, scale 49.72), the top view may show both
  sides of CULLNONE atomics as the GE draws them (design review S-1): drawn from both sides that one dome alone covers
  2,735,276 more pixels; with the domes hidden the change is 1,522 pixels on Rhalta_2 and 18 on Hub_3.

## 4. The textured top view

`OblivionPspTopView` over `WorldTopDown`, lazily tiled (`TopDownTileSource`; built on the first tile, never through the
scene's content provider), over the very scene the 3D view gets: hidden sets `scene.editor` (Shared's world lowering
draws default-off sets: with Rhalta_4_Demo's 12 hidden containers drawn, 6,101 pixels change by more than 8) and
`scene.ceilings`; CSkyDome domes drop out by their sky presentation; both sides of CULLNONE atomics.

Ladder (Inferred design, Measured inputs): from the footprint's corner (`OblivionPspWorldFrame.Footprint`, widened to
one unit a side where the world is narrower), 64 pixels a unit halved while the finest level exceeds 8,192^2 samples,
each further level half the last, down to one 512-pixel tile. 2007-1-31: 40 zones at 64, 28 at 32, 4 at 16.

The 2D map's layers: the top view (shown, the default picture: owner call Q4) and the stored-color picture
(`oblivion-psp.surface`, hidden) in one exclusive group `oblivion-psp.picture`, then the entities and the links.

Measured (top-view-2 to top-view-7, one-sided): placed objects own 3,479 / 189 / 111 pixels of Rhalta_2 / Hub_3 /
RhaltaOb_7 at the zone-fit scale; the GE bake brightens lit zones over the stored picture (+8.81 Rhalta_2, +7.23
RhaltaOb_7) and equals it on unlit Hub_3 (1,527,363 of 1,527,365 pixels); the up-facing triangles are 14,258 (Rhalta_2:
11,502 world + 2,756 placed) and 18,196 (Hub_3: 16,416 + 1,780), two readers.

## 5. Marker headings

An entity marker's heading is atan2(at.Z, at.X) radians of its matrix's at row, map (x, y) = document (x, z), Shared's
convention; none when the at row's ground part is at most 1e-4 long. It is the map direction of the instance's model +Z,
so 2D and 3D agree by construction; that +Z is the front is Assumed (as the start pose). Measured over the markers of
both layers: 189 of 189, 2,997 of 3,034, 4,547 of 4,589, 4,605 of 4,659 (twice) and 371 of 371. Shared draws a heading
only through a footprint or a directional icon, so it is data until one exists (footprints: a follow-up, owner call 7.4).

## 6. Inspection and selection

A 3D click on a placement and a selection of its 2D marker name the same element: both show the entity's lines and the
placement block (model, hidden at load, ceiling, each drawn atomic's draw class, blend table, cull, lighting and texture
slots, the model key, the heading), computed when the scene is built, so the presentation keeps no clump alive.

## 7. Stated approximations and open items

- The 3D view's own approximations (lighting, fog not drawn, MatFX UVs at rest, bind pose, the additive, table-0 and
  in-place Blend lowerings) carry over to the top view.
- The top view multiplies texel and vertex color in linear light; against the GE's 8-bit modulate it is darker by a mean
  of 4.8 to 5.1 levels of 255 (Rhalta_2, Hub_3, RhaltaOb_7; 4.05 on Hub_2). Static: the 3D Layers toggles do not repaint
  it; a placement outside the world's footprint is clipped; at 32 or 16 pixels a unit some texels average.
- The ceilings rule is a name rule (Inferred).
- A scene load now reads the zone's geometry and builds its parts: an entry that changed since the catalog read it fails
  the scene load (InvalidDataException), not only its model. Catalog thumbnails frame their capture by a geometry-free
  framing scene and load the scene only on a cache miss.
- Open: the first-tile and 3D-first latencies (G1, G2); the composed row and sampler-descriptor counts on the largest
  zones (recorded by the Bucket-B composition test); whether Shared uploads one texture per composed image row or per
  image object; whether a click through the sky reaches a dome placement; placements leaving the footprint (not counted);
  3D counterparts of entrance, exit, spawner, trigger and light markers.
