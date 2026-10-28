# Brotherhood of Steel: per-object scene instances, object and actor markers

Package bos-level-instances (Package B of the bos-map-layers design), 2026-10-28. Design:
TestOutput/bos-map-layers-20261027/DESIGN.md sections 3.B and 4.B (a copy sits in TestOutput/bos-level-instances-20261027).
Evidence: the instances investigator's report (TestOutput/bos-map-layers-20261027/instances/) and the independent
verifier's VERDICT.txt (binding: only CONFIRMED claims are stated as facts here, each with its claim id). Clean room: the
inputs are docs/formats/bos-level-worlds.md and BMT's own source; no executable was read for this package and
bgda-explorer was never opened. Package A (docs/formats/bos-map-layers-20261028.md) is this package's base.

## 1. What BMT showed and what it shows now

Before this package a level's 3D scene placed ONE instance, the scene reader's composed level, so a click in the 3D view
selected the whole level, and the 2D map marked only the Player1 starts. Now the scene places one instance per part of
the level the scene reader reads, a click selects one object, actor, held weapon or the ground, and the 2D map marks the
placed objects and actors with the same identities, so a selection carries between the views.

What the game draws does not change: the documents are the scene reader's (one decode path, `bmt.bos.level`), placed at
the transforms the composition used (the world and the ground at identity, an object at
`BosLevelSceneObjectMatrix.Of(angle, scale, position)`, a weapon at the actor's matrix times the bone and the hardpoint).

## 2. The scene's instances

In the scene reader's composition order (`BosLevelSceneComposition`):

| Instance | Identity | Model key |
|---|---|---|
| the world | `0x4000_0000_0000_0000` (`GeometryElement`) | `<level>#world` |
| each placed object, classes 1, 2, 3, 13, placement order | `0x0200_0000_0000_0000 \| index` | `<level>#object/<document>` |
| each placed actor, class 0, placement order | `0x0300_0000_0000_0000 \| index` | `<level>#object/<document>` |
| each drawn held weapon, its actor's placement order, slot order | `0x0400_0000_0000_0000 \| slot << 16 \| actor index` | `<level>#object/<document>` |
| the ground, when the level draws a ground record | `0x4000_0000_0000_0001` (`GroundElement`) | `<level>#ground` |

`<document>` is the scene reader's own document name: `#MESH`, `#MESH/#TEXTURE`, and `@#ANIMATION` for a posed actor.
The start markers keep family `0x01`. A placement list's count is an s16 (spec 14.1), so every index is below 2^15
and the families cannot overlap (design R15, in-9 premise CONFIRMED). The bare level identity still resolves to the
composed level document.

Retail (in-1, in-8, V-4 CONFIRMED): PS2 7,799 object and 2,568 actor instances over 54 levels, Xbox 7,701 and 2,501
over 53; 1,047 and 1,045 weapon instances; at most 517 instances a level (WARE_2: the world, 515 placements, no weapon,
the ground), far under the 4,096 placements one Shared composition admits (design R12). The 5 weapons on CRB_2's empty
hardpoints are not drawn, so they get no instance and no marker (owner call O-7); the actor's inspection lists them with
the reason. Every transform the composed level accepted is finite affine, the test Shared's `WorldSceneInstance` and the
composer's `ModelScenePlacement` share (design R11, in-15 CONFIRMED).

The part documents: the world part declares `scene.markers` alone (its markers node), the ground part `scene.collision`
alone (its root, node 0), the object documents none; the part documents the composition itself places declare none, so
the composed document declares each conventional set exactly once (`BosLevelSceneParts`). The adapter's default-off
`scene.collision` (`BosLevelWorldDocumentSource.HiddenLayerSets`) keeps hiding the terraces, now on the ground part.

## 3. The 2D markers

Two marker layers after the starts, both visible: `bos.objects` ("Placed objects (classes 1, 2, 3, 13)") and
`bos.actors` ("Actors (class 0)"). A drawn-class placement is a marker when it passes the placed-object pass's own
record checks, `BosLevelSceneObjects.Precheck` (its fields read, its `+0x30` mesh tag is not 0, a class-3 record's
`+0xC0` is 0): one rule for the marker and the instance. On retail this selects exactly the placed outcomes (design R14,
in-1 and in-8 CONFIRMED: counting the meshless placements gives 8,189 / 8,091 instead). The map load reads no model, so a
marker whose mesh then fails to draw (unresolved, refused, no visible triangle, over budget; none on retail) says so in
its Inspection once the scene is loaded, and before that it says "yes if its mesh resolves and keeps a visible triangle".

Position: the placement's x and y (map y = -world y); heading: the stored angle, as the starts'; label: the placement's
name (the name its record is keyed by), else the record key in hex; category by class, the legend's categories 2 to 6
(actors, world objects, weapons, inventory items, traps). At most 515 markers a level, far under Shared's 262,144. The
map's bounds take in every marker (an object east of the automap's rectangle widens them).

Held weapons have no marker (3D only). Actors and their weapons are left out of the textured and height top views and
shown as the actor markers (owner call O-4); placed objects stay in the picture.

## 4. Inspection

A 3D click answers from the scene's element table (`BosLevelWorldElementTable`, built when the level's parts are read,
never holding the documents): for an object or actor its class and name, record key and index, placement index,
position, stored and drawn angle, scale and jitter (not applied), mesh and texture tags with their clumps, submesh count
and hidden and drawn masks, alpha class with its source and the mode drawn, the depth write as drawn (from the alpha mode)
and as the game does it (from +0x08 bit 4), an actor's rest pose and every weapon it spawns (drawn, with hardpoint and
bone, or why not), and the lighting line; for a weapon its wearer and slot and hardpoint; for the ground its records and
triangles. The world keeps the level's description.

Lighting, stated: the objects, actors and weapons draw lit by the viewer's default light (a lit material, metallic 0,
roughness 1); the game's character lighting (setCharAmbient and the char lights, bos-vertex-lighting-20261013.md) is
not applied.

## 5. Lifetime and cost

The world source reads a level's parts once (a Preview read: decoded textures) and keeps one level's part documents,
instances and element table (`BosLevelWorldParts`), never the scene reader's inputs (on a disc image those hold the
clumps read whole). A scene load now reads the parts before it builds the scene (the scene needs every placement's
transform and document), so the work the presenter's first model load did moves to the scene load, and the presenter's
model loads hit the cache. A level the scene reader refuses now fails the scene load with the reader's reason (no
retail level does; LAB_1 and PS2 LAB_2B still fail Shared's budgets later, in the presenter). The top view reads the
same cached parts, so 2D and 3D read a level once between them. The bare level key is composed by a fresh read into its
own one-entry cache; no view asks for it. Memory and time are measured at integration (Package A's 4.A.8).

## 6. Stated approximations and open items

- Actors stand at frame 0 of their rest animation, lit by the viewer's default light (unchanged).
- Depth writes follow the documents' materials, not the record's +0x08 bit 4 (unchanged from Package A): Shared writes
  depth for an Opaque or Mask material and none for a Blend or Additive one, so the 44 depth-writing Glowing Radscorpion
  placements (Additive) draw without one and a bit-4 record drawn Opaque or Mask draws with one. The Inspection's "Depth
  write" row states both halves: what the viewer draws, from the document's alpha mode, and what the game does, from
  bit 4, and says when they differ.
- Exact pixels after the split are Inferred, not proved: Shared depth-sorts transparent draws with source order as the
  tie-break (review D-21), so the capture comparison against Package A's baseline decides.
- Open: the sampler descriptors a composed WARE_2 needs (in-5 PARTIAL; measured by BosLevelWorldInstancesRetailTests,
  Shared request S-2 only past 1,024); whether the Layers panel lists a set several part documents declare as one entry
  (each set is declared by one part here); the presenter's picking (in-3 UNVERIFIED: no Shared change is expected).
