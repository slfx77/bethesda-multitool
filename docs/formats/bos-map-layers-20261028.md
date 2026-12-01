# Brotherhood of Steel: the level's 2D layers and the 0x48 additive draw

Package bos-map-layers (Package A), 2026-10-28. Design: TestOutput/bos-map-layers-20261027/DESIGN.md (sections 1 to 3.A, 4.A,
6 and 7). Evidence: the investigators' reports (top-view/, alpha/, instances/) and the independent verifier's
VERDICT.txt (binding; only CONFIRMED claims are stated as facts here, each with its claim id). Clean room: the inputs are
docs/formats/bos-level-worlds.md, bos-texture-alpha-20261012.md, bos-vertex-lighting-20261013.md and BMT's own source;
no executable was read for this package and bgda-explorer was never opened.

## 1. What the game draws and what BMT shows

The game's automap (world header +0x6C, spec 13.4) is a picture of the GROUND PATCHES, the walkable area, drawn at 0.12
texels a world unit: its silhouette fits the ground-patch height edges far better than the drawn surface's (best
chamfer BAR 0.53 against 2.79 on the PS2, 0.33 against 2.59 on the Xbox; V-1, measured). Its reveal and its rotation
with the camera are run-time state.

Before this package BMT's 2D map of a level was that automap alone. The owner ruled (2026-10-14) that the automap is one
of the 2D layers, as the other 3D games' textures, vertex colors and heights are. A level's map now holds four raster
layers in one exclusive group (MapLayer.ExclusiveGroupId `bos.raster`, so a view shows one at a time) and the starts:

| Layer | Visible | What it draws |
|---|---|---|
| `bos.top` | yes (owner call O-1) | the textured top view of the very scene document the 3D view draws |
| `bos.lighting` | no | the S11 vertex color Cf of the world elements alone |
| `bos.height` | no | the height of the highest drawn OPAQUE or MASK surface, a ramp per level, gray by default (section 3) |
| `bos.automap` | no | the game's own automap, fully revealed, north up (unchanged) |
| `bos.starts` | yes | the Player1 placements (unchanged) |

A map built without its tile sources (a reader failure, a test) keeps the automap alone, visible, and the starts.

## 2. The top view rule

| Rule | Label | Evidence |
|---|---|---|
| The top view is the up-facing front of every triangle of the scene the 3D view draws (BosLevelWorldSceneBuilder's one composed instance at identity, lowered as the 3D view lowers it), highest wins, in the scene's frame (map x = world x, map y = -world y). A mirrored element keeps its authored front by the placement's determinant (TopDownFacing). | Read (BMT); measured counts | tv-1, tv-3 source census: BAR 36,994 of 90,404 world triangles before document placement. Current float32 scene placement retains 37,019 on PS2 and 37,018 on Xbox (BosLevelWorldTopViewRetailTests). The earlier source census also recorded MILL_3 260,149, RINS_3 279,090 and LAB_2B 397,289. |
| Front only. Drawing both sides moves at most 0.05% of drawn texels (7 of 25,728 on BAR, 293 of 567,312 on LAB_2B). | Measured | tv-4 CONFIRMED |
| The top view hides `scene.collision` (the ground terraces lie MORE than 0.5 above the highest drawn surface on 10.8% (BAR), 17.4% (MILL_3), 10.6% (RINS_3), 14.9% (LAB_2B) of covered texels: drawn, they would override real surfaces) and `scene.markers` (mesh-less). | Measured | tv-2 PARTIAL (the collision half measured) |
| The ladder's extent is the automap's rectangle (BosLevelWorldFrame.AutomapBounds): 0 kept vertices outside it on the seven measured runs. | Measured | tv-11 CONFIRMED |
| Every Player1 start lies on a drawn automap texel and a covered top-view point: PS2 7 of 7, Xbox 6 of 6 (rows read top-down: 4 of 7, 3 of 6). | Measured | tv-10 CONFIRMED |
| The world textures already carry S11's Cf (palette exact, texel bake, vertex colors for untextured); a lighting-only picture needs Cf without textures. | Read | tv-6 CONFIRMED |

Ladder (Assumed, owner call O-9): 4 pixels a world unit at level 0 (`BosLevelWorldTopView.FinestPixelsPerUnit`), each
next level half of it, `TopDownLevelLadder.ForExtent`: 1 + ceil(log2(longer side in level-0 pixels / 512)) levels, so the
coarsest fits one tile (BAR: 2,758 x 2,633 units, 11,032 x 10,532 pixels, 6 levels).

Bounded reduction (stated approximation, owner call O-9): by the ladder's definition level k is the 2^k box reduction of
level 0, so the first fitted view of a large level would render 116 Mpx (BAR) to 941 Mpx (LAB_2B) (tv-13 PARTIAL, the
arithmetic). `TopDownBuildOptions.MaximumReductionSteps` = 2 makes a level above 2 the 4 x 4 box of a raster sampled
directly at its base level (k - 2): the base render takes that level's density for its frame and its texture footprints
and the triangles binned to the level-0 pixels it covers. Levels 0 to 2 are exact reductions of level 0. Arena keeps the
unbounded definition, byte for byte.

## 3. The lighting and height layers

Lighting (`BosLevelSceneSurface.Lighting`, read by `BosLevelSceneModelReader.ReadWorldLighting` under the inspection
purpose, so no texture is decoded): the world elements alone, each one untextured, white, OPAQUE, unlit primitive whose
COLOR_0 is the sRGB-to-linear transfer of Cf / 255, so a display shows Cf itself: 0x80 (the unlit 1.0) as code 128, the
GS's overbright range above it (the textured route's white texel min(255, (255 x Cf) >> 7) clamps at 1.0 and gives 255,
127, 255 for Cf 0x80, 0x40, 0xFF). Stated: placed objects, actors and water carry no S11 color and are left out, and a
cutout's holes are filled (no texel is read, so none is tested).

Height (owner calls O-3 and O-5): the highest drawn OPAQUE or MASK surface of the textured top view (the first pass's
winner, before any BLEND or ADDITIVE fragment), encoded through `TopDownHeightRamp` (v = clamp((h - min) / (max - min)),
the sRGB gray round(255 v); an empty range paints 128) over the set's OPAQUE and MASK corners' range, and only then
reduced, so a reduced pixel is the premultiplied mean of ramp colors. It is not the ground tables' walkable height (the
point query, spec 12, what the automap traces): the two agree within 0.5 on only 8% (MILL_3) to 49% (BAR) of covered
texels (V-2 CONFIRMED), so they are two layers; the walkable one is a follow-up. The layer's label names the rule; the
range is known only once the surfaces are built, and `classic map export --colors height` prints it.

Height colors (owner note of 2026-10-28, the presets of the later 3D games, Gray the default, chosen from a dropdown;
2026-11-11): the 8-bit ramp code is colored by a look (`TopDownHeightLook`) before any reduction, each look a World tab
heightmap preset applied to the code exactly as the World tab tints its 8-bit gray (`HeightmapColorScheme.Shade`): gray
(the World tab's White, whose multiplier 255 / 255f is exactly 1, so it draws the code itself, byte for byte the former
picture; no separate White, owner call O-1), amber (255, 182, 66), green (26, 255, 128), blue (100, 180, 255) and red
(255, 67, 42), each channel (byte)(code x (tint / 255f)), truncated, and colorful (the World tab's 9-zone elevation
gradient of code / 255). Because the looks are not linear, a reduced pixel is the mean of the look's colors, never the
look's color of a reduced gray. Explore > Maps shows a "Height colors" dropdown in the side panel's Settings for a
level's map; a choice shows the Height layer (owner call O-2) and is kept for the app's run, across levels and sources,
Gray at each start and never saved (owner call O-3). Stated: colorful has 256 steps per level, and a reduced colorful
pixel can be a color the gradient never shows.

Actors (owner call O-4): since the per-object instances (Package B, bos-level-instances-20261028.md) the scene places
every actor and held weapon as its own instance, and the textured and height pictures read only the world, the ground
and the placed objects (classes 1, 2, 3 and 13, which stay in the picture); actors are shown as markers instead (the
actors layer), held weapons not at all. The map's Inspection says so.

## 4. Streaming and lifetime

`BosLevelWorldSource.LoadMapAsync` reads no model: it creates three `TopDownTileSource`s over the level's ladder (top and
lighting paint surfaces, height paints heights through the ramp its function computes once from the built set, colored
by the source's look; the Maps pane's Height colors choice sets the look, which moves the source's generation, so the
view discards the old look's tiles and briefly shows nothing in that layer until the new tiles arrive). The
first tile a view asks for builds a surface set inside the source's gate from the one cached Preview model (which the
presenter's model load reads too) or the cached lighting document; the last two sets are kept by level and picture, and
the height layer renders the textured set. The tile sources need no input lease: a build reads the install under the
gate, and disposal retires every tile source (awaiting its build) before it takes the gate and releases the install.
Stated costs, to be measured at integration: the cached Preview model is a second copy of the level beside the
presenter's, and a first build holds the gate for a whole level read.

## 5. `classic map export`

An input the classic locator detects as a Brotherhood of Steel install (the PS2 build folder, the Xbox extracted tree, a
disc image the one disc-install rule admits, or a level file inside an install) takes this route; `-e` names the level by
identity, directory code or long name, ignoring case. `--colors textures|lighting|height|automap|all` writes
`<code>_top.png`, `<code>_lighting.png`, `<code>_height.png` and `<code>_automap.png`, the top-view pictures being the
ladder level the map's tiles render. `--scale` is pixels per 16 world units, a power of two from the ladder's coarsest
level to 64 (4 a unit); automatic, the largest within 4,096 pixels. A scale the ladder does not hold, an existing output,
`--colors diagnostic`, `--location`, `--weather` and `--thin-walls off` are refused by name; Arena refuses `lighting`,
`height` and `all`. `--height-colors gray|amber|green|blue|red|colorful` colors the height picture (section 3): gray, the
default, keeps `<code>_height.png`, another look writes `<code>_height-<look>.png`, and the report names the look. It is
refused without `height` among the pictures, for any input that is not a Brotherhood of Steel install, disc image or level
file, and with `--world-entry`.

## 6. ALPHA_1 0x48: Shared's Additive

| Rule | Label | Evidence |
|---|---|---|
| 0x48 decodes A = Cs, B = 0, C = As, D = Cd: out = Cs As / 128 + Cd, clamped; As = At under TFX 3. | Read | al-8 CONFIRMED (bos-texture-alpha-20261012.md) |
| 27 PS2 mesh tags (of 648), 27 (mesh, texture) pairs over 10 textures; 524 placements a console in 24 levels (WARE_2 135, WARE_1 112, BAR 12, RINS_3 2, MILL_3 4), 480 without a depth write, the 44 others all the Glowing Radscorpion mesh 51D7E92F. | Measured | al-1, al-2, al-5, al-12 CONFIRMED |
| Shared Additive is RGB SRC_ALPHA / ONE / ADD, alpha ONE / ONE, depth tested, no depth write. | Read | al-9 CONFIRMED |
| BMT's lowered alpha min(255, (At x 255 + 64) / 128) / 255 is within 0.00196 of At / 128, so in display codes Additive reproduces the GS within 1 code. | Measured | al-10 CONFIRMED |
| 0x44 (normal blend) equals 0x48 over black and separates over a lit destination by 15.7 / 30.9 / 57.1 / 72.0 codes (gray 32 / 64 / 128 / 192): a capture over the void cannot discriminate. | Measured | al-8 CONFIRMED |

BMT: `BosObjectAlpha.Decide` returns `BosObjectAlphaMode.Additive` for the class, the scene material is
`SceneAlphaMode.Additive`, the PNG tRNS is the former 0x48 Blend's bytes (At x 255 / 128, holes 0), so no image changes;
the rule id is `bmt.bos.level.object-alpha/2`. The top view composites Additive as an add (TopDownRasterizer's second
pass, tv-16).

Stated approximations: the sum runs in linear light where the GS adds display codes (never worse than the former Blend on
the verifier's grid, equal over black; al-11 PARTIAL); the 44 Glowing Radscorpion placements the game draws with a depth
write draw without one; the Xbox game blends 85 tags SRC_ALPHA / ONE at about twice the weight and draws Corona_19 as an
alpha-tested card (al-7 CONFIRMED). BMT drew the PS2 rule on both consoles (owner call O-6) until BOS-XBOX-LIGHT
(2026-11-30, decided by rule on 2026-11-23), which draws the Xbox's own on the Xbox (`bmt.bos.level.object-xbox-alpha/2`:
the 85 tags additive over min(255, 2 a') without a depth write, Corona_19 an alpha-tested card, the environment class
opaque until reflect.xpu's alpha output is read, every other object alpha tested at ALPHA_REF 0x40); the PS2 is unchanged.

Exports (owner call O-2; the route is Read by the design review, D-3, in Shared at the pin, not verified: VERDICT al-13
UNVERIFIED; checked at integration 4.A.7): BMT authors ONE material for the class, Additive and lit, and the view draws
it Additive. Until Shared request S-1 lands, Shared's GLB writer lowers that lit Additive material to its Degraded brightness-alpha BLEND
fallback (ModelGltfBlendPreparation: `material/alpha` Degraded, `material.blend-rendering-unverified`, "the source is lit
... brightness-alpha BLEND fallback; its RGB blend equation is not preserved"; `material/ordinary-fields` Converted,
`material.fields-lowered-for-blend`), so a GLB shows BLEND where the view shows Additive. The request to keep a lit
Additive material as BLEND with Shared's presentation record is the foundation's, one request with psp-zone-export's S-4.

## 7. Open

- G1 and memory on the large levels (first fitted view and surface-set memory; world texels alone BAR 9.46 M, MILL_3
  32.4 M, RINS_3 28.4 M, LAB_2B 37.4 M, LAB_1 51.2 M, tv-14 CONFIRMED) are not measured in BMT: integration step 4.A.8.
- The finest density's texel use per triangle (tv-12 UNVERIFIED).
- Whether BAR's default start frame shows any 0x48 placement (al-16: heading not checked); the gate's bos-ps2-bar and
  bos-xbox-bar entries capture the default start pose (owner call O-10).
- The registration between the top view and the automap is within 1 to 4 automap texels by the game's own placement rule
  and up to about 6 on some levels (V-3): register a layer against the ground, never pin an exact overlay.
- Height colors: the dropdown is not yet checked in the GUI, and the map shows no legend. The other classic height
  pictures keep gray (owner call O-4): Redguard's `redguard.height` and the Daggerfall wilderness's
  `daggerfall.wilderness.heights` are placed rasters with no tile source or generation, and Shadowkey's height ramp is a
  floor-plan fallback no retail zone shows.
