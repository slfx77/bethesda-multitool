# Van Buren (the cancelled Fallout 3, 2003-12-9 PC prototype)

Written 2026-11-29 (VB-OPEN). New notes for this area go here, not into CLAUDE.md. The build is staged at
`Sample/Builds/Van Buren (2003-12-9, PC - Prototype)/` and resolves in tests through
`RealAssetPaths.Classics.VanBuren()`.
⛔ CLEAN ROOM: `kran27/VanBurenTools` is GPL; never open or consult it or any other Van Buren tool's source. Every
format here was derived from the data by exact tiling; F3.exe's own code is the behavior oracle where a reader cites
it (`VanBurenMapFile`).

## Detection

- `BethesdaGame.VanBuren`, appended after `FalloutBrotherhoodOfSteel`. Markers (all three, existence only):
  `resource.rht`, `English.stf`, `data\_CRT.grp`. F3.exe (MZ, 3,194,880 bytes) is no marker: a copy of the data
  without the program is still the install; its `GameLayouts` row (`F3.exe`, root `""`) gives platform PC.
- ⚠ No `.grp` is mounted and none is a declared artifact: `data\_CRT.grp` is in `ClassicMarkerOnlyFiles` and the
  profile has no archive globs. A glob, or `_CRT.grp` as an ordinary marker, makes `FileTypeDetector` call a `.grp`
  classic data, and Explore then plans the install folder instead of the archive: `data\Maps.grp` loses the route to
  its levels' Map Viewer card.
- What opens the install: the folder, F3.exe, English.stf, resource.rht (Explore plans a Folder rooted at the
  install; `stats`, `list`, `show` load it). What stays an archive: every `data\*.grp`.
- The tree: `English.stf` 254,846 bytes, `resource.rht` 346,410, `data\` 24 `.grp` holding 7,044 entries (six are
  12-byte empty archives), plus a second `Sounds.grp` under `data\Demo\data\`.
- Sounds in Explore > Assets (CLASSIC-AUDIO-PLAY, measured 2026-12-14 over all 24 `.grp`): RIFF lives only in
  `data\Sounds.grp`, 113 `.wav` members, every one RIFF WAVE PCM (104 `fmt `/`data`, 5 with `LIST`, 4 with
  `fact`/`DISP`/`DISP`/`LIST`; 59 with an 18-byte fmt chunk; 54 with their data at 44). Each is asked for its format
  in its first 80 bytes through the backend's prefix read, so the 4 members over 4 MiB are asked too, and plays as a
  canonical 44-byte-header WAV of its first data chunk's whole frames. Without `resource.rht` the same sounds list as
  `NNNNN.RIFF` and are named by those bytes; a member that is not RIFF WAVE stays Raw.

## The .grp container

Little-endian: 2, 1, the entry count, then `(offset, size)` pairs; payloads tile from `12 + 8 * count` to EOF, 24/24
archives. No magic: the probe is the full tiling walk, run LAST of the real formats; its step in the probe chain and
the wording a damaged one gets are in `archives-and-disc-images.md`. ⚠ Entries carry NO name: `resource.rht` names
every one by `(group, index)`, 7,044 of 7,044.

### Authored names (VB-NAMES, 2026-12-15)

Beside its `resource.rht` an archive lists every member by its authored file name, in directory order: `CR_Ant.b3d`,
`CR_Ant.skl`, `zz_TestMapsMarkTest.map`, `btnclick01.wav`. The index gives the name and a type number; the extension is
F3.exe's own (the function at 0x499f10 from file extension to type number, 44 extensions over 37 numbers;
`VanBurenResourceNames`). The build's files agree: a map's header cites `MarkTest.8` and `MarkTest.rle`, the scripts
load as `NAME.amx` and `NAME.dlg`, and the maps cite templates as `NAME.CRT` and the like.

- Two numbers stand for several extensions, and the member's first bytes choose: 100 is `b3d`, or `g3d` (the text source
  of a model; one member, `CR_Monsta`); 200 is any still image, of which the build holds 1,614 TGA and 39 BMP.
- No two of the 7,044 names are equal ignoring case, across all 24 archives.
- ⚠ The name is not the one inside a model: 444 of the 3,912 B3Ds that parse call their mesh something else, so
  `classic mesh` looks for the listed name first, then for the mesh name, and takes an entry number too.
- The mechanical name `NNNNN.<TAG>` (position, and the payload's first four bytes) remains where no index lies beside
  the archive, for a member the index leaves out, and for a whole archive when the index names a position past its end.

## Models and pictures in Explore > Assets (VB-MODEL-PREVIEW)

Measured 2026-12-15 over all 7,044 entries with Python readers of our own; the drawing rules are F3.exe's, read in its
code. Opt-in pins: `VanBurenAssetsRetailTests`.

- **Pictures** (resource.rht type 200, 1,653): 1,529 plain TGA (image type 2), 85 run-length coded TGA (type 10, all in
  Interface.grp), 39 BMP. Without the index they list as `NNNNN.BIN` and `NNNNN.BM8`, `.BMF`, `.BMH`, `.BMV`, `.BMX`:
  the letters are the header's own bytes. `VanBurenPicture` tells them by the header alone, and its test gives the
  index's own answer for every entry: 1,653 yes, 5,391 no. ⚠ The BOTTOM row is stored first in 1,556 of the 1,614 TGAs;
  three carry an image ID field before the pixels.
- **A model's texture** is a name (`CR_Ghoul_LG.tga`). Without its extension and compared without case it is a
  resource.rht name, unique in the build, and the entry beside it says which archive and position
  (`VanBurenModelTextures`): 7,356 of 7,368 references, 37 of them in another archive than the model. ⚠ The other 12
  name five files the build does not hold (MusMadMax_LG, MusMadMax, Items_drop, DS_Junktown1,
  MES_Archenbridge_02Pavement); their 11 models draw untextured and say so.
- **The shader name decides the surface** (33 names, `VanBurenShader`): `NO_TEXTURE...` draws the lit vertex color
  alone, every other name texture x lit vertex color; `_2X` doubles the result; `IMAGE_VERTEX_ALPHA` reads texture x
  vertex alpha, `IMAGE_ALPHA` the texture's, any other name the vertex's; `_ALPHA` turns the alpha test on (GREATER,
  reference 127 in the opaque pass, 0 in the blended ones); `INVISIBLE` is never drawn (1 group, in Tiles.grp). `LM`
  adds the LEVEL's lightmap, which no model holds: the scene says so.
- **The blend** is the material's own word: `OPAQUE`, `ALPHABLEND` (source alpha, inverse source alpha) or `ADD` (source
  alpha, one); no group of the build uses another.
- **Two-sided**: a converted group's first render-state byte is its culling switch (1 culled, 0 two-sided; the next byte
  says whether it casts a shadow); a source-form group takes bit 1 of its material's last dword.
- **The doubling**: the viewer multiplies two 8-bit values and clamps no product, so the factor goes into the vertex
  colors while they stay at or under half, and otherwise into the texture (by twice the group's brightest channel, with
  the colors divided by it). Over the groups brighter than half the mean error is 0.008 of full range, against 0.178
  when the doubled color is clamped alone.
- ⚑ **A person's coordinates address a JOINED picture**, not the one a group names. For a creature whose model's name
  opens with `HumM` or `HumF` (case counts; 0x466920) the game stretches the skin and the picture of everything worn
  over the cells of one texture (0x564F90; the cells at 0x6FB128, four doubles each). As u0 v0 u1 v1: skin 0 0 .5 .5;
  `Bod` 0 .5 .5 1; `Sho` .5 0 .75 .25; `Hea` .75 0 1 .25; `Bac` .5 .5 .75 .75; `Han` .75 .25 1 .5; `Fee` .75 .5 1 .75;
  `Hai` .5 .25 .625 .375; `Bea` .5 .375 .5625 .4375; `Mus` .5 .4375 .5625 .5; `Pon` .5625 .4375 .625 .5; `Eye`
  .625 .375 .75 .5; `Van` .625 .25 .75 .375. Read as coordinates of its own picture, a face shows a black band, the
  sleeves turn black and the hair one flat color: it looks like broken alpha and is not. `VanBurenJoinedPicture` turns
  them into each picture's own: 556 groups of 432 models, none of whose coordinates leaves its cell; `HumMSkl` and
  `HumFSkl` use the whole of their own picture. ⚠ The cell follows the COORDINATES, not the part's name: 16 models use
  several, such as a suit that holds bare arms. ⚠ The model's name is the one `resource.rht` lists, not its node's. The
  joined picture keeps each part's alpha (D3DFMT_A8R8G8B8; 512, 256 or 128 square for `_LG`, `_MD`, `_SM`).
- ⚑ **A source-form model is stored at a tenth of its size** (every prop of `Props.grp` without the `1C` flag, the
  effects, the main menu's boxcar and all tiles but one). The model cache's callers all pass 10 (0x6FF0D8) and the
  source-form loader multiplies each point by it (0x527050); the converted form is stored multiplied. The 50 props that
  the build holds in both forms are exactly ten to one, and a tile named `Int10x10` is stored one unit wide, an `Ext5x5`
  one half a unit. `VanBurenB3DFile` hands out the multiplied points. Read as stored, the boxcar of the main menu is
  three feet long, not 31, and so are 15 placed doors and consoles a tenth of their size: every door of the tutorial
  vault, its elevator, the vault entrance in the mountain.
- **Checked against the running game** (December 15, 2026, in Windows XP, its character screen and the Junktown
  tutorial): hair fades into the scalp by its vertex alpha, leaves are cut at the reference, painted ground blends by
  its vertex alpha, and window glass (`NO_TEXTURE_VERTEX_ALPHA`, vertex color alone) covers what lies behind it by
  half, all as the rules above say.
- **A GLB** (`classic mesh export`) holds the same surfaces: the alpha test is `MASK` at one half, both blends are
  `BLEND` (glTF has none that adds, so the material's extras keep the game's shader and blend words), the pictures are
  embedded with the doubling in them, and `COLOR_0` is linear.
- **The frame** is left-handed with Y up: the viewer's is (x, z, y) with two corners of every triangle swapped, which
  turns and never mirrors.
- 3,912 of 3,915 `B3D` models draw (8,392 groups, 7,356 textured). The three others (Critters.grp 01322 CR_Badger, 01325
  CR_Bear, 01327 CR_Sheep) come from another exporter version, which numbers its scene tokens higher (0x35 where the
  others open with 0x1C). F3.exe refuses them as well: its token switch (0x4de784) ends at 0x1C and answers "invalid
  token: ". The 547 Granny payloads stay raw; 25 of them hold a mesh.

## Levels: scenes, light and the walk grid (VB-LEVELS, 2026-12-15)

Measured over the build's 39 scenes with a Python decoder of our own
(`TestOutput/matrix-plan-20261116/VB-LEVELS/oracle`); the drawing rules are F3.exe's, read in its code. Opt-in pins:
`VanBurenWorldRetailTests`.

- **A level** is the members of one stem: map (resource.rht type 1300), scene (400), walk grid (1700) and the area map
  `<stem>_AM` (200). 38 maps (`Default_StartMap` in Engine.grp, the rest in Maps.grp), 39 scenes, 42 levels in all:
  Test_Building, Test_Junktown_fences_metas and Weapon_Ammo_Item_Test1 have no scene, and no map names the scenes
  Test_Ext5x5, Test_City_Building05_b, 0501_Chiefs_Fallout_Shelter_Surface and 0301_Mining_Cave_2.
- **The scene file**, little-endian: `8TRE`, the content length, then chunks of tag and length: `HEAD` (16 bytes, the
  fourth dword counts nodes and leaves), optional `LGTD`, optional `LVLD`, `MATD`, `TXTD`, `VTXD`, `TREE`. Together
  2,017,032 vertices, 1,937,077 triangles and 7,765 octree parts.
- `VTXD`: a count, then per buffer `VTXB`, length, vertex count and the chunks `XYZ ` (3 floats), `NRML`, `DIFU` (B, G,
  R, A bytes), `TXUV` and `LMUV` (2 floats each).
- `MATD`: `INFO` (count), then `MATR` of 196 bytes: shader name at +4 (64 bytes), blend word at +0x58 (16), surface
  sound at +0x68 (32), surface word at +0xC0. A texture can move: the bits at +0x88 are 1 SCROLL_U (rate at +0x8C), 2
  SCROLL_V (+0x90), 4 SIN_U, 8 SIN_V, 0x10 ROTATE, 0x20 ANIMATE, with their numbers up to +0xBC (set at 0x4bf4b4; the
  names are those of the parser at 0x4d5380). One of the 304 materials uses any: the Mainmenu's clouds, SCROLL_U 0.005
  (the rate's unit was not read). The app leaves them still.
- `TXTD`: textures + 1, names + 1, then the names (`TXTR`): the textures first, then the light maps. Light map l is the
  l-th name after the textures, in list order; its `.ctx` is stored in Maps.grp under the same stem as a picture. A
  run's texture number indexes the WHOLE list (CanyonWater01 uses a light map as a texture). ⚠ Mainmenu lists `_1`
  before `_0`; that list order counts there is assumed, not read.
- `TREE`: nested `NODE` (64 bytes: box, two dwords, eight children) and `LEAF` (32 bytes: box, vertex buffer, flags),
  each with an optional `IDXD` holding `IDXS` and `FLGS`. `IDXS` is u16 words: `0x8000 | material` and the length in
  words of what follows, `0x4000 | light map` and its length, then per texture its number, an index count and the
  indices, padded to an even number of words. `FLGS` is one surface word per triangle.
- ⚠ `FLGS` is one byte wide in 22 files and four in 17, while every DECLARED length counts one byte a triangle: in the
  wide files the end of `TREE` runs past the content length. Until this was read that end was taken for a trailer.
- ⚠ **The surface word** is the triangle's, not its material's: they differ on 25,286 triangles. Bit 1 two-sided; 0x10 a
  roof; 8 a wall that turns see-through with its roof; 4 a surface hidden at load that appears with the roof off; bits 5
  to 8 the building. The game fades one building's roof to nothing and its walls to 40% (102 of 255) within 300 ms; the
  app takes every building of a level together. The parser's names for them are TWO_SIDED, TOP_STORY, BTM_STORY,
  BTM_STORY_INT and BLD_NUM01 to 15. Bit 0 is FLOOR by its place on that list and by what carries it: 98% of its area
  lies level, against 39% of the rest. The code we read does not use it.
- **Light**: `SK_BASE_LM_2X` draws 2 x light map x texture. Its effect also adds the lit vertex color, but sets the
  ambient light to 0, so only a placed light could add anything; whether the game gives a level's own surfaces any was
  not read, and the app gives them none. What stands in the level takes them (below).
  `BASE_LM_2X` doubles in both stages: 4 x texture x vertex color x light map (2,977 triangles, all of vertex color
  127). A name without `LM` draws texture x vertex color, twice that with `_2X`. 764 triangles have an `SK_` shader and
  no light map page: the app gives them their vertex color; what the game draws there was not seen.
- ⚠ **The map's color (EMAP header) does NOT darken the level itself**, only what stands in it. Each surface of a level
  carries a light whose ambient color is white less the map's color (set at 0x4bfcc8, handed over at 0x5062d0), so the
  two always add up to white. The app multiplied by the map's color until 2026-12-16 and drew sky, poles and wagons two
  to five times too dark. Against the running game at 1600 x 1200, with its own cameras from sys.ini: the opaque
  surfaces of the tutorial level agree within 8 of 255 on 91% to 97% of their pixels, and Mainmenu's misses are its
  moving clouds and what stands in front. The game's own lighting switch (Ctrl+L) leaves a surface without a light map
  as it is (median ratio 1.00), while the player turns two to three times brighter. 22 of the 34 maps of Maps.grp that
  have a scene state black, and where the scene places no light either, the game's objects are black: the app draws
  those under white (one object, in Test_Mesa_Tiles).
- **Cutouts, checked against the running game**: a bush (`BASE_IMAGE_ALPHA_2X`, `OPAQUE`) is cut hard where the
  texture's alpha, filtered between its mip levels, passes 127 of 255. The mean difference over three bushes is 12.0 of
  255 with that rule, 13.9 with 112 or 143, 18 to 19 with 96 or 160, and 22.6 when the card is blended instead. A
  blended decal (`SK_BASE_LM_VERTEX_ALPHA_2X`) follows its vertex alpha. `NO_TEXTURE` and `INVISIBLE` (365 triangles) as
  for models, above.
- **How a light map is sampled**: filtered between texels, and it REPEATS at the page's edge. Start-up sets both filters
  to linear on every stage (0x5bdb9a, 0x5bdba9); only the shadow pass (0x4b96e5) and the screen text (0x5bf16c) clamp a
  stage, stage 0, and set it back to wrap (`lmedge.py`: 3,423 of 4,240,440 corners lie within half a texel of an
  edge, where holding the edge is up to 89 of 255 off). The white flecks at the ends of the vault's wall segments are in
  the light map itself: no corner of that level touches an edge.
- ⚠ **Which way up**: Y is up and the frame left-handed, so a view from above has +X to the right and **+Z UP the
  picture**, and the walk grid's first row is the bottom one. The developers' own `_AM` pictures are green where the
  grid holds 47: with the rows turned they agree better on all 33 levels whose sizes match, cell for cell on 25. The
  app's 2D plan of an archived map was upside down until 2026-12-15.
- **The walk grid's frame**: cell (0, 0) lies at the low X, low Z corner of the octree's root box, 0.5 units a cell
  (`LVLD`). `LVLD` also holds `LVL0`, the placed lights of each cell (below).
- Explore > Maps on the install lists the levels with five pictures (roofs off, roofs on, heights, the area map, the
  walk grid) and the map's placements as markers; `classic map export` writes the pictures. All 3,864 triangles of the
  test scene aarontemp2 carry flag 4, so its view with the roofs on is empty, as in the game. The pictures from above
  draw no placed model; the 3D view does (below).

## Levels in 3D, and where the placed objects stand (VB-LEVELS-3D, 2026-12-15)

Read in F3.exe's code; the counts are a Python decoder's of our own (`TestOutput/matrix-plan-20261116/VB-LEVELS-3D`).
Opt-in pins: `VanBurenWorldSceneRetailTests`; the shaders' pixels: `VanBurenLevelDrawWarpTests` (`RUN_GPU_TESTS=1`).

- **Placement**: an `EME2` entity holds three position floats, then three rotation floats in radians: yaw about Y, pitch
  about X, roll about Z, in that order (`D3DXMatrixRotationYawPitchRoll`, called at 0x47272B), then the position. The
  same numbers as .NET's `Matrix4x4.CreateFromYawPitchRoll`; no scale. 175 entities: 18 name a template the build does
  not hold, 157 have a model (56 models, 87,574 triangles), 89 are turned and none is tilted. 111 of the 157 stand in
  levels that have a scene.
- **The document's frame** is right-handed with Z up: (stored X, stored Z, stored Y), each triangle's last two corners
  exchanged. ⚠ Without the exchange every floor is a back face and the level shows from below only.
- **One unit is one foot**: the human model HumMNor.b3d stands from 0.041 to 6.088 units. An inference from that size,
  not read in the code; only the viewer's walking speed and eye height use it.
- **The opening view** is the game's own (0x586830, 0x4C6430): it looks along +Z, 38.5 degrees down, from 350 units with
  a 10.5 degree lens. The app keeps that direction and target but uses the viewer's 60 degree lens, from where as much
  of the level is visible (55.7 units away). The target is the map's first entry point that is not (0, 0, 0), else the
  middle of the level, held inside `ECAM`: four floats, the rectangle the target may move in, as (low X, high Z, high X,
  low Z). 31 of the 37 maps of Maps.grp state 0, 1000, 1000, 0.
- The game clears to 0xFF000100 and no map switches its fog on (EMAP `FlagC` is 0 on all 37).
- **Light per pixel**: the route (`VanBurenLevelDrawRoute`, `level_vanburen.*.hlsl`) multiplies the stored bytes of
  picture, light map and vertex color and clamps once at the end, as the texture stages do. ⚠ Near misses: the product
  in linear light, or a clamp before the light map, gives other bytes (the WARP test's values separate them).
- **Draw order** (0x494CA0): first what is opaque or cut out (alpha reference 127, depth written), then five blended
  passes without depth writing (reference 0): source alpha over, multiply, two subtracting ones, add. Each pass draws
  the models (0x4913E0), then the level's own surfaces (0x4911B0), by vertex buffer and then in list order; the passes
  hold no sort by distance. ⚠ The app's viewer draws one part per material, the farthest center first, and has no
  setting for this order. From a camera at 38.5 degrees that shows (more than 8 of 255) on 2,874 of 1,129,472 blended
  pixels, in two of the 13 levels that show any: 03_Tutorial_Junktown and Canyon_Random_02 (`oracle/order.py`; the
  list order is taken as the octree's).
- Shaders over the 39 scenes, in triangles: `SK_BASE_LM_2X` 1,307,874, `BASE_2X` 331,358, `NO_TEXTURE` 116,934,
  `SK_BASE_LM_VERTEX_ALPHA_2X` 105,814, `BASE_VERTEX_ALPHA_2X` 55,545, the others under 10,000 each; 23,634 triangles
  blend and no level adds (`ADD` occurs on models only).
- **Layers**: the roofs (98,597 triangles, shown) and the surfaces the game shows only when a roof is off (37,629,
  hidden as at load) switch for the whole level. ⚠ A cutaway that is also a roof never shows. The walls do not fade.
- The largest level, 0202_Spelunking, is 295,250 triangles in 171 draws.
- **Placed lights** (`LGTD`, read and drawn since 2026-12-16; `VB-OBJECT-LIGHTS`): 197 in 22 scenes. A record
  (`LGTR`, 64 bytes): kind (0 point, 166 of them; 1 spot, 31), falloff, color, position, direction (NaN for a point),
  intensity, range r, 1.0 (not read), and a spot's inner and outer half angles. The game hands them to Direct3D 9
  (0x4be880) without ambient or specular color. Falloff 0 does not weaken and reaches 5,000; 1 is 1 / (1 + 19 d / r) up
  to r; 2 is r / d up to 20 r; 3 is r x r / (d x d) up to 4.47 r. ⚠ The reader adds 1 to the falloff as it loads it
  (0x5b0d1a) and the conversion compares the sum, so the program's numbers are one higher than the file's.
- **Which light reaches what**: `LVLD`'s `LVL0` names the lights of each half-unit cell: for every 32 cells a byte
  offset and a mask (highest bit first), then u16 lists whose top bit changes from one to the next. ⚠ Its first row lies
  on the HIGH Z edge, unlike the walk grid's. Every frame the game asks it once for each person, creature and thing, at
  the object's POSITION (0x545aa0, 0x5afce0), and lights the whole model with the answer: of the 111 placed objects in
  levels with a scene, 90 are reached, by up to 5 lights at once.
- **The formula**, Direct3D's for each vertex before the triangle is drawn: clamp(vertex color x (map color + the sum
  of light color x intensity x falloff x cone x cosine)), then the texture stages. The app bakes it into the colors of
  a model of its own for each object that a light reaches. Two things differ. Normals at a person's joints are made a
  unit long again after the pose, which the game was not seen to do (0.5% of a level's summed light at most). Lights
  that belong to effects (fires and the like) are not drawn, since the effects are not.
- Open: the 18 placements without a template; effects and sounds are markers only; nothing moves.

## People and creatures as a map places them (VB-PEOPLE, 2026-12-16)

`VanBurenFigureBuilder` builds a creature from its template as `F3.exe` does when a map opens; the 3D levels draw it.
Read in `F3.exe`; 106 of the 108 `_CRT` templates draw (two name no model) and agree with a reader of our own in Python
in their triangles, pictures, weapon, clip and the middle of their surfaces (118,014 triangles).

- **What it wears**: the template's own twelve pairs (part name, picture) go on first, then every item of its list in
  order (0x40A430): an armor takes off the parts it flags and puts its own on. The pairs' order is head, hair, ponytail,
  mustache, beard, eyes, body, hands, feet, back, shoulders, vanity, in `GCRE` (`VanBurenCreature`, version 4). ⚠ `GITM`
  (`VanBurenItem`, version 1) stores them in another order, with a byte between some: head, five take-off flags, hair,
  beard, mustache, eyes, ponytail, body, back, hands, a flag, feet, shoulders, vanity.
- **A part's model** is the body model's name, an underscore and the part's name (`HumMNor_BodVaultSuit`), compared
  without case. A name without a model is worn and not drawn.
- **What clothes hide**: a part's model lists regions of the body (node token `1B`, which an earlier reading called
  occlusion zones: `Chest`, `UpperArms`); the body's groups of those names are not drawn.
- **Pictures**: the skin is the one the template's `EEOV` states, whatever the body (two women of the tutorial name a
  man's), else the body's own; a part's is the one its pair states, else its model's own. They fill the cells of the
  joined picture (above). Weapons keep their own.
- **The weapon** (`GITM`'s held model, `WP_...`) hangs on the bone `R Handle_1` (0x469CF0). The first dword of `GIWP` is
  its class, which chooses the hold (0x463B80): 1 and 6 `1H`, 2 and 3 `2HR`, 4 `2HH`, 5 `2HS`, 7 `2HO`, 8 `2HC`, any
  other `Una`.
- **The pose** is the first frame of the idle clip. Skeletons are resource.rht type 600 under the body model's name,
  clips type 700: `HumM_Def_2HH_Idle_01` is model, posture, hold, motion, number. A creature spawns in `Def`; without a
  clip the table at 0x6F3960 puts another motion in its place (`Def` to `Com`, `2HS` to `2HH`, two hands to one, one to
  none). Each is asked for under the model's own name, then without its last three letters (the build: `Nor`, `Str`).
  ⚠ A Granny unit is ten of a model's. ⚠ The bones in the `B3D` file only give the weights' names. ⚠ A track's curve
  without knots is the identity, not the skeleton's value; a bone without a track keeps the skeleton's.
- **A composed creature** (`GCRE`'s flag: the floating eyebot) holds groups that exclude each other, and shows the
  body's regions and the groups its template names. The eyebot has no unarmed clip and keeps its stored pose.
- `EEOV` (`VanBurenEntityOverride`, 0x552000; versions 0 to 2) opens each template and each placement: name, 3 bytes, 2
  dwords, conversation, script, counted (text, dword) pairs, 5 bytes, skin, a byte count of texts, from version 1 two
  bytes, from version 2 the belongings, which are carried and not worn. All 460 of the build read to the last byte.
- ⚠ The prototype's radscorpions are people: their templates name the models `HumMNor` and `HumFWir`.

## EEN2 entity templates (`VanBurenEntityTemplate`)

- Layout: `EEN2`, u32 0, u32 = the offset of the `GENT` chunk, THREE u16-length ASCII strings, 5 bytes, then chunks
  `tag[4] + u32 version + u32 length` with the length counted FROM THE TAG (the 12-byte header included), tiling to
  the record's last byte. 285 of 285 walk; the first chunk is `EEOV` on all 285; each holds exactly one `GENT`, 44
  bytes, version 1; the +8 dword is its offset on 285 of 285.
- The eight groups and their chunk sequences: `_AMO` 20 `EEOV GENT GITM GIAM`, `_ARM` 22 `... GITM GIAR`, `_CON` 48
  `... GOBJ GCON`, `_CRT` 108 `EEOV GENT GCRE`, `_DOR` 13 `... GOBJ GDOR`, `_ITM` 5 `EEOV GENT GITM`, `_USE` 18
  `EEOV GENT GOBJ`, `_WEA` 51 `... GITM GIWP`. resource.rht types: 3500, 2500, 3600, 1400, 2600, 1800, 2700, 2400.
- Strings: the first is a MODEL, a mesh name resource.rht lists, on 282 (3 empty), only 176 distinct values; the
  second is empty or `*_INV.dds` (79); the third is empty except on 50 weapons (`*_ACT.dds`).
- The 5 bytes are `01` then a dword of 1 (272) or 0 (13: `_CRT` 12, `_DOR` 1). Not interpreted; neither are the
  chunk interiors.
- ⚠ Near misses, each failing all 285: TWO strings before the 5 bytes (what `VanBurenEntityRecord` reads), four
  bytes instead of five, a length of the body alone. ⚠ The lenient reader SCANS for tags, and the digits and capitals
  of a weapon's third string read as one (`223M` in `WP_223Minigun_ACT.dds`, 3 weapons): never build a chunk list
  from the scan.

## GENT string ids

- Dwords 0 to 3 of `GENT` are `English.stf` ids, ONE-BASED: id n is the directory's string n - 1, and 0 is none.
  Zero-based, `Ammo9mm` (ids 869, 870) is named with its own description and described as "A first aid kit.";
  `KitsFirst_Aid_Kit` becomes "Security Kit". Against the model string's words the one-based reading scores 59 of 107,
  zero-based 24, plus one 9.
- Non-zero per slot: 107 / 34 / 20 / 7; non-empty text 107 / 34 / 19 / 6 (id 285 is an empty string: Bobby's second
  pair). 0 ids past the table. Slots 2 and 3 are a second name and description by their prose (`GMC Soldier` /
  `Cpl. Armstrong`); which name the game shows when is not established. Dwords 4 to 7 are not interpreted.

## Identity of the records (`VanBurenRecordSource`)

- The NAME is the identity: resource.rht names all 285 templates (285 distinct), and the maps cite a template as
  `NAME.EXT` (EXT = the group stem without `_`): of the 226 length-prefixed `NAME.EXT` strings in the 37 `Maps.grp`
  EMAPs, 215 name a template of that group (the 11 others name templates the build does not ship). A scan, not the
  `EME2` walk.
- Record types `VAMO VARM VCON VCRT VDOR VITM VUSE VWEA` (one per group), `VSCR` (scripts) and `VSTF` (strings).
  EditorID = the resource.rht name (`Weapons9mm_Autoloader`), never the model string. FormID = `Compose(0x63,
  ClassicNameHash.Of("NAME.EXT", 24))` for templates, `Compose(0x65, ClassicNameHash.Of("NAME.dlg" or "NAME.amx",
  24))` for scripts, `Compose(0x64, id)` for strings (BoS holds 0x60 to 0x62, Oblivion PSP starts at 0x6D). 0
  collisions over the 285 templates, 0 over the 119 scripts.
- A FormID collision THROWS, never renumbers: "resource.rht names two templates NAME.EXT." when the two keys are equal
  ignoring case (the hash folds case), else the widening message. An entry the index does not name keys on
  `_GRP\NNNNN.EEN2` (EditorID `_GRP_NNNNN_EEN2`); none on retail.
- Fields: Template, Group, Entry, EntryName, ResourceType, Chunks, Model, Texture, SecondTexture, and each non-zero
  id with its text (`NameId`/`Name` ... `SecondDescriptionId`/`SecondDescription`); an id the table holds empty shows
  an empty text; DialogueScript and EntityScript when EEOV names them (below). FullName = the name, else null (178
  templates). `ModelPath` stays unset: the model is a mesh name inside a `.grp`, not a path.
- EEOV's body holds, at +13, two u16-length strings: a conversation (a type-300 name) on 4 of 285 (`Critters00_TMBobby`
  and `CrittersTestocles` name `00_Testocles`, `Critters00_TMCpl_Armstrong` names `00 Corporal Armstrong`,
  `Critters00_TMFrank` names `00 Frank`) and an entity script (`NAME.amx`) on 58, all resolving. No other offset from
  +8 to +18 gives a non-empty name that resolves (empty strings read at several, so they are no control); the 13 bytes
  before them are not interpreted.

## A creature's numbers, and the characters the demo writes (VB-CHARACTERS, 2026-12-16)

The demo has no saved games. It writes a new character as `My Documents\F3\Characters\NAME.CRT` (0x429EC7) and loads
it again by name; `save decode`, `save report` and Explore's Saved games read that file. One made in the demo in a
Windows XP machine was the check: 1,521 bytes, a template like those of `_CRT` whose `GCRE` is version 5 (one dword more
after the items) and whose last chunk `GCHR` holds the name.

- `GCRE`'s numbers in order (loader 0x40B6A0; the names are those of the script functions that return the fields):
  seven attributes (Strength, Perception, Endurance, Charisma, Intelligence, Agility, Luck), level, two dwords, race,
  age, gender, ethnicity, one dword; then four counted lists: skills as number and points, perks as number and rank,
  traits, tag skills. Then the portrait. No code of the demo gives the unnamed dwords a meaning (the first holds 3,000
  on two of the five creatures of level 3), and no string names the 82 perks; neither is shown.
- ⚠ A template lists only the skills that have points: 57 of 108 list none, a character lists all 13.
- **The skills' order** is Firearms, Melee, Unarmed, Barter, Persuasion, Deception, Mechanics, Medic, Outdoorsman,
  Science, Security, Sneak, Steal (`English.stf` 83 to 95). ⚠ Strings 313 to 326 name them in alphabetical order, which
  is not the stored one: `GetTotalSkill` (0x409830) adds to the points 50, 50, EN + 2 ST, 3 CH, 3 CH, IN + 2 CH,
  PE + 2 IN, PE + 2 IN, EN + 2 PE, 3 IN, AG + 2 PE, AG + 2 PE, PE + 2 AG. The app shows that total and the points;
  all 26 numbers are those of the demo's own character screen.
- Race 0 is Human; 3 is on dogs and 5 on machines, and the build names neither. Gender 0 is male, 1 female.

## English.stf (`VanBurenStringTable`)

- 3, 1, the count, 16-byte records `(offset, length, file length, 0)`, strings tiling to EOF: 3,281 strings, 35
  empty. ⚠ WINDOWS-1252 (`EsmStringUtils.DecodeGameText`), not ASCII: 50 strings hold bytes above 0x7F, 0x96 (the en
  dash, U+2013) 52 times, 0x94 and 0xE0 once each (ids 653 and 296 among them); an ASCII read turns each into '?'.
  The template strings and EEN2 names hold no byte above 0x7F.
- Markup kept in the text: 1,606 strings open with a color code (`{c16711680}` 1,025, `{c255}` 556, `{c13209}` 25;
  `{c16711680}` marks the player's replies and `{c255}` the NPC's lines, measured on the conversations below),
  `{i` 116, `{u` 31, `{b` 25, `<TOKEN>` 62.
- The 3,246 non-empty strings are `VSTF` records: EditorID `STF_<id:D4>`, fields Id, Length, Text (one line).

## Compiled scripts (`VanBurenSmallScript`, `VSCR` records)

Read 2026-12-02 and independently verified (TestOutput/format-census-20261202/reads/vb-compiled-scripts: READ.md,
verify/VERIFY.md, VERIFIED WITH CORRECTIONS); the oracle is F3.exe's own loader, `Script_Small::Load()` 0x5a8880.

- `Scripts.grp`'s type-1200 (83, entity and map scripts, loaded as `NAME.amx`) and type-300 (36, one conversation
  each, loaded as `NAME.dlg` by `DialogueManager::BeginDialogue` 0x55edb0) entries are compiled Small scripts, AMX
  file version 6, little-endian, debug opcodes kept. Entries 0 and 1 (`globals`, `locals`) are type-800 INI text.
- ⚠ DETECT BY THE MAGIC `0xF1E0` at +4, never by the tag: the first dword is the image SIZE, so the mechanical
  `NNNNN.<TAG>` spells 28 tags over one format (`00003.U` is size 0x5580). `Maps.grp`'s `00029.H` is a walk grid.
- Header (52 bytes): size (= the entry, 119/119), magic, file version (F3.exe loads up to 6), AMX version (at least 6),
  flags (2 on all: debug info; bit 0, 16-bit characters, is refused; bit 2, compact, is not expanded), record size 40
  (F3.exe refuses another), cod, dat, hea (= size), stp (hea + 16,384), cip (-1), then the publics, natives, libraries,
  public variables and tags offsets. The five tables tile [52, cod) in that order, 40-byte records (u32, 36-byte name).
- The code walk uses F3.exe's operand table (relocation walk 0x5cc540; `VanBurenSmallOpcode.OperandKind` pins it):
  119/119 land on dat and 54,626/54,626 jump, call, switch and case targets land on an instruction start, read as code
  offsets relative to cod. ⚠ The walk landing on dat does not pin the table: a BOUNDS read with no operand stays in step
  on all 49 scripts that hold one. Function names come from SYMBOL (low byte 9; 16,133 = PROC 16,133). Strings in the
  data block are UNPACKED: one character per cell.
- Calls: arguments pushed last first, `PUSH.C` of the BYTE count, `SYSREQ.C`, `STACK count + 4` (25,369/25,369). ⚠ After
  a `CALL` no STACK follows: the callee's RETN removes the arguments. A constant can read both as an id and as a data
  offset: the native's parameter says which (`StringArguments`, `StringIdArguments` in `VanBurenDialogueWords`).
- ⚠ F3.exe checks the argument count of some natives (0x59af40): the 14 three-argument `FloatingSpeechText` calls (13 in
  `04 Marie`, her barks) and one two-argument `GetGlobal` call are REFUSED at run time ("Invalid number of
  paramters"), so those barks never show. `VanBurenSmallNatives` lists only the checks read in code.
- `VSCR` fields: Script (`NAME.dlg` or `NAME.amx`), Group, Entry, EntryName, ResourceType (labeled Dialogue script or
  Entity script), Source (the `.sma` path, FILE 0), Include1..n, FileVersion, AmxVersion, Flags, CodeBytes, DataBytes,
  StackHeapBytes, Functions, Public1..n, Native1..n, PublicVariables, Refused1..n (`function: native passed/checked`),
  and for a conversation Nodes, NodeLines, Replies and StartLink. ⚠ Four names exist as both types (`10 Caravaner`,
  `10 Mormon`, `10 Worker`, `13 Salvager`, two compiles of one source differing in the path's case): the suffix keeps
  their keys apart.

## Conversations (`VanBurenDialogueScript`, `VanBurenDialogueView`)

- Rebuilt from the code as F3.exe runs it, never emulated: `OnStartDialogue` CALLs the start link `RL1_N1` (36/36). ⚠
  A conversation enters at RL1_N1, NEVER at N1: no script calls N1, the editor's "Starting Conditions" node, so the view
  does not list it. A link function (`RL<n>_N<k>`) tests its conditions and CALLs a node function `N<m>` or calls
  `SetNodeTextFunction("EndDialogue")`. A node function names itself (`SetCurrentNodeName`), names its reply function
  (`NU<k>_N<k>`) and registers its lines (`RegisterNodeText(id)`); the reply function registers each reply
  (`RegisterReply(n, id, "RA<n>_N<k>", "RL<n>_N<k>")`).
- Retail: 36 conversations, 504 nodes, 642 lines, 1,676 replies, every reply linked (608 name EndDialogue, 602 only
  it). Ids are ONE-BASED: `RegisterNodeText`'s id is a `{c255}` line on 583 of 642 (zero-based 223) and
  `RegisterReply`'s a `{c16711680}` line on 1,474 of 1,676 (zero-based 853): `{c255}` is the NPC, `{c16711680}` the
  player.
- Conditions and actions are the script's own functions, named with the calls their bodies make
  (`RC1_N2: IsDumbPC(), GetGlobal("04_Marie_Talk")`), never evaluated. ⚠ The name does not give the polarity: a
  condition holds when its function returns non-zero, and what the function compares is not shown
  (`00 Corporal Armstrong`'s `LC1_R1_N1` calls `GetGlobal("00_Vault_Door_Seen")` and holds when that global is 0). A
  function whose body only returns a constant is read as such: a condition returning 1 always holds and is not shown,
  an action returning one does nothing. A call is a condition when a JZER or JNZ tests its result right after; a
  forward JUMP right after an event marks the events before its target as Otherwise (the generated if, else if chains).
- The Dialogue tab: one quest node per conversation (editor id `NAME.dlg`), its Start (one row per way RL1_N1 goes
  on, a node's row opening it), then its nodes in number order, each titled by its first line, each line a row
  behind its conditions offering every reply the node registers. A reply is the player's line; a click steps straight
  into the node its link always opens (the link's own actions then show in the reply's Details), else into the link's
  ways on. Markup (`{c255}`, `{i}`, `{}`) is left out of
  the shown text and kept in Details. The speaker is the templates whose EEOV names the conversation (4 of 36), else
  the conversation's name; its NPC picker row draws that name alone (the templates are in Details and the speaker's
  editor id). Van Buren has no voice for these lines: no speaker box. Browse word "Conversation".
- English.stf stores 495 of its 3,281 lines wrapped whole in their own quote marks (950 is `"I like dogs!"`, quotes
  included; 88 of the 495 run past 40 characters; measured 2026-12-03). A call that names one shows it in one pair:
  the stored pair comes off before the 40-character cut (`FloatingSpeechText(?, 950 "I like dogs!", 5000)`).
- Not read: how the game shows a node whose conditions let two lines register; which loader field fills the entity's
  DLG name (object +0x1fc; EEOV's name is the measured candidate); the 32 conversations no template or map names.

## Damaged inputs

A missing or malformed file degrades SILENTLY, as Battlespire's source does: a group archive that does not tile, or
an EEN2 record that does not walk, contributes no record; a script that F3.exe would not load (`VanBurenSmallScript`
says why) contributes no `VSCR` record and no conversation; without English.stf the templates keep their ids and lose
their texts, the conversations show notes in place of lines, and there are no `VSTF` records; without resource.rht the
templates and scripts keep their archive names and the Dialogue tab finds no conversation. Only a FormID collision
throws.

## In the app

The records list under "Other Records" (stats: "Other"), one group per signature; the Actors tab says the game has no
actor table; the folder's Maps pane shows the levels (above), and `data\Maps.grp` opened by itself still opens each map
in the classic 2D pane as its walk grid and placements. The Dialogue tab shows the 36 conversations (VB-SCRIPTS).
Assets lists a `.grp`'s pictures and models with tiles (above). Retail
counts are pinned by `VanBurenRecordSourceRetailTests` and `VanBurenScriptsRetailTests` (opt-in), measured
2026-11-29 and 2026-12-02 by read-only census scripts that share no code with BMT. The conversations are not yet looked
at in the app.
