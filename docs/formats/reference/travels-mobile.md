# TES Travels mobile games: Stormhold, Dawnstar, Shadowkey, Oblivion mobile

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## Notes that opened the group "Archive commands"

```text
#   Dawnstar .lmp lumps: "-name-" + BE u32 offset + BE u16 length, the directory ending exactly
#   where the first payload begins and payloads tiling to EOF with no gaps.
```

## Notes that followed `sprite info` in the command list

```text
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
#     id x 5,000 Stormhold / x 8,000 Dawnstar): no file holds a cell. The layout draws each map's floor plan from a
#     port of the wall generator (section "Stormhold and Dawnstar: generated interiors"). Dawnstar's 37 map names
#     are the one 37-entry String[] list a class initializer stores in a static String[] field of its own class
#     (i.class on retail), read from the class file as data (TravelsMapNameLiteral, `44190d36f`, nothing runs): entry k
#     names map id k + 1, found by shape, never by class or field name; "exactly one" is counted among the class
#     files that read (on retail all 13 read); none or several leave the maps numbered and the layout's detail says
#     why. ⚠ The count before anewarray is the instruction before it in a LINEAR decode: reading the byte before the
#     opcode misreads bipush 6..8 as iconst_3..5. The names show in the Explore > Maps labels and the layout's map
#     markers, the inspection's Name fact and the 37 DGEO records (FullName, Name, NameSource); Stormhold's do not
#     change. Bucket B: TravelsMapNameLiteralRetailTests (the 37 names, their joined SHA-256, i.class's SHA-256, the
#     literals of every class initializer of the JAR), TravelsWorldRetailTests.Dawnstar_ListsTheSameLayout_Named. The
#     tests passed in the Mobile session's own build copy (a separate clone at `f127b86fb` with the Shared pin
#     `7728388c`, the package applied; build.ps1 -Full -AnalyzerProfile Development, both targets, 0 errors, November
#     16): of the classes it named (Travels, JavaClass, RecordSource, the mobile map commands and others) 1,774 tests,
#     1,392 passed, 0 failed, 382 opt-in skipped; with `RUN_BUCKET_B=1` the Travels, JavaClass and RecordSource classes
#     1,567, 1,566 passed, 0 failed, 1 skipped. The Full analyzer profile and the whole default suite were not run, no
#     other build of `44190d36f` is recorded, and nobody has looked at the names in the app window.
```

## Notes that followed `classic map` in the command list

```text
# ⚑ A J2ME title IS its JAR: `stats <file>.jar` works on Stormhold/Dawnstar/Oblivion mobile because
#   ClassicGameLocator matches the install markers against the archive's ENTRY NAMES, and the
#   analyzer mounts a file source as an archive and a directory through the profile — so a JAR and
#   the directory it was unpacked into behave identically. Shadowkey's root is the Symbian
#   application directory (…\system\apps\6R51); an Oblivion PSP root is one extracted UMD tree,
#   or the UMD image itself since 2026-10-15 (the GR.ARC note above).
#   Travels record synthesis (measured 2026-09-05): Stormhold 440 (S* — classes, races, skills,
#   items, spells, monsters, sprite families, drops, dungeons, NPC strings), Dawnstar 482 (D*, the
#   SAME table readers over its .lmp lumps plus helptext), Oblivion mobile 616 (OMAP levels, OATL
#   atlases, OMSC scripts, OMTX lang strings; 636 with the OMAC actor templates since `f6c85d836`; 1,186 with the
#   definition block records since `893bb1412`; 1,261 with the OMCV conversation records since `041ab6557`),
#   Shadowkey 9,365 (SZON zones, SENT placements, STRG
#   triggers, SSUR surfaces, SMSH meshes, SSPR sprites; 13,447 with the STXT strings since `5b06bd9f3`;
#   14,982 with the SSIM scripts since `f11958839`; 15,499 with the SMNU menus since `1e8fafea3`; 16,562 with the SDEF, SPRD and SSND records since `e17127c5a`) and Oblivion PSP 87
#   (OPAK pack entries, keyed by a NAME hash so a cross-build diff over the seven dated betas compares like with
#   like; with 300 OPIT, 179 OPRU, 139 OPIC, 95 OPJE, 87 OPCV and 22 OPQU records for 2007-4-27 since `b80d9f304`).
```

## Shadowkey, Stormhold and Dawnstar: map PNG export

```text
classic map export <Shadowkey-application-folder> --world-entry shadowkey/zone/NAME -o <directory>
classic map export <Shadowkey-application-folder> --world-entry shadowkey/zone/NAME --colors diagnostic -o <directory>
classic map export <Stormhold-or-Dawnstar-JAR-or-folder> --world-entry travels/dungeons -o <directory>
classic map export <Stormhold-or-Dawnstar-JAR-or-folder> --world-entry travels/dungeons --colors automap -o <directory>
classic map export <Stormhold-or-Dawnstar-JAR-or-folder> --world-entry travels/dungeon/N --scale 8 -o <directory>
```

The entry must match the selected install's world catalog exactly. Shadowkey uses its Symbian application
directory (`system/apps/6R51`). Travels accepts the game's JAR or extracted directory and uses one-based
dungeon numbers. The command draws the existing GUI `MapDocument` in catalog framing: default terrain,
shapes, paths, marker footprints, labels and grid. It keeps the document's coordinates, including raster
orientation already set by its builder. A selected Travels dungeon frames that area of the world layout, each map
with its generated floor plan and, as markers, its monsters, chests and people (where the game puts them at the
start; monsters can move and chests can be emptied in play).

Shadowkey's default `--colors textures` selects its floor plan, or the same named diagnostic fallback
used when floor-plan art is unavailable. `--colors diagnostic` writes three pictures: floor height,
solid cells and ceiling height, each with the default overlays. Travels accepts `textures` for its
existing colored layout and `automap` for the in-game map alone in the games' own colors
(`<stem>_automap.png`: the layer `travels.game-map` with no overlay and no grid, 5 px a cell, the large
in-game map's, unless `--scale`; section "Stormhold and Dawnstar: the in-game map"). Other color modes
(`diagnostic` included), `--storey` and Arena-only options are refused.

`--scale` is an integer from 1 through 32: pixels per Shadowkey tile or Travels cell. Omitted scales
start at 8 and 4 respectively (5 for Travels' `automap`) and shrink when needed to keep either side
within 4,096 pixels, including 32 pixels of framing margin. An explicit scale that exceeds this limit
is refused. Each PNG is staged
before publication; cancellation or failure preserves that file's existing destination. A later failure
in a diagnostic batch may leave earlier complete PNGs in place. Printed results identify the map and
terrain selection, including a missing-art fallback.

The cell grid is planned by Shared's `MapGridDrawPlan`, as in the viewer: no grid line is drawn where
cells are under 4 pixels apart, so a Shadowkey zone at 1 to 3 pixels a tile (given, or shrunk to fit)
has none, and none either when an axis would need more than 401 lines.

This portable renderer uses the existing Magick.NET dependency. Labels use installed Segoe UI and
Consolas on Windows, and DejaVu Sans and DejaVu Sans Mono on Linux; missing fonts cause an explicit
failure. It does not change system font settings. Nearest-neighbor raster enlargement preserves source
pixels. Reduced-raster filtering, glyph rasterization and antialiasing can differ from Win2D, so these
outputs do not establish pixel-identical native rendering or original-game fidelity. Dynamic tile,
marker, shape and view-raster sources are refused rather than silently omitted.

Since `67e3bc522` a marker's label, here and in Oblivion mobile's export, is placed by its text's measured extents (the
installed font's metrics, MobileMapLabelPainter.MarkerOrigin): right of its marker, or left of it when the right side
would pass the image's right edge, then clamped so that the text stays 5 pixels inside the left and right edges and 3
inside the top and bottom; the marker, the text, the font size and the framing do not move, and a name wider than the
image stays clipped (MobileMapPngExportTests). Built and tested by the foundation alone: a Full production compilation
at `c2e917c98` with the Shared pin `0a7c7b7d` and these changes ("succeeded"), then a test-only Full build with 0
errors, and "the 79 selected cases all pass", 0 skipped.

## Stormhold and Dawnstar: generated interiors

- The cells of maps 2 to 37 are generated, never stored. `TravelsWallGenerator` ports the one wall generator of
  both games (`JavaRandom`: java.util.Random as far as the games call it, seeded with id x 5,000 in Stormhold and
  id x 8,000 in Dawnstar; the door codes are geomin.dat columns 4, then 5). The hub (map 1) is a fixed 19 x 19
  pattern, different in each game (`TravelsHubPattern`).
- A grid is indexed [x][y], x east and y south. Its digest is the SHA-256 of the cell bytes in the game's own
  order, byte 35 x + y (the hub: 19 x + y). ⚠ Row-major bytes give another digest.
- Cell values after the walls: 0 open, 1 rock, 8 the one special cell of a dungeon, 32 a person's cell
  (Dawnstar's special cell in maps 3, 12, 21 and 30; the hub's people). ⚠ The carve guard is an equality and
  differs by game: Dawnstar keeps a cell that is exactly 8 or 32, Stormhold only 8.
- Compared on 2026-11-15 with the games' own generators run as a black box (the games' class files, unchanged, on
  a desktop Java, Zulu 25.0.5; Dawnstar's generator classes with two stand-in classes for its MIDlet and its
  splash screen, Stormhold's map class alone): all 72 dungeon wall grids of the two JARs named below are equal
  (Dawnstar's with its monster and chest bits cleared), Stormhold's next two draws after the walls are equal on
  every map, and Dawnstar's hub is equal. Stormhold's class seeded as Dawnstar's (id x 8,000) gives Dawnstar's
  grid on 32 maps (on 3, 12, 21 and 30 its special cell holds 8, not 32) and, on all 36, the next two draws the
  written rules make after Dawnstar's walls (Dawnstar's own generator goes on to its objects, so its dump holds
  no such pair). Stormhold's hub is from the written rules; on 2026-11-15 the 14 captured views of the camp gave 0
  differing pixels against a picture drawn over the same written grid (section "Stormhold and Dawnstar: the game's
  screen"), so its rock along the cells those views read is the game's (Inferred: a view tells only rock from not
  rock); the rest of the hub is not compared. The record of the generator run: the JARs
  test_dawnstar_176x208_eng.jar (SHA-256 10ea99d687e7c1a7a2cbed7552b73302ce248b94f66665db7b9703c08a978cd7) and
  "The Elder Scrolls (2003)(Vir2L Studios)(v1.0.10).jar" (SHA-256
  d9a813196a5116b99ce54278efe392b1aee977973bc42aa756426447828fc26b); geomin.dat 222 bytes, SHA-256
  8a9aaa5abc0e623e74061e87a1bddf04a1347ac415ff742f41cdfd9ef9cc1d82 (Dawnstar's lump member has the same bytes);
  the Dawnstar dump, 247,109 bytes, SHA-256 877b7beed84f21f9dd3b73efdc35eac634b20a16e3c9e7c4af7104c7cb702549; the
  Stormhold dump, 361,666 bytes, SHA-256 b9441660c2b61151bea58b38054434cfdba90d465e5f0971385ee28004b73744. The
  unit tests' literals cite this section as their retained provenance.
- The games' room loop has no bound. The port stops at 100,000 attempts and refuses the map. It also refuses a map
  on a draw where the game's own generator fails (a room origin drawn from the minimum int). A refused map keeps
  its plain footprint and its inspection says why. No retail map is refused (21 to 63 attempts).
- Not generated: dropped items. The objects: section "Stormhold and Dawnstar: objects". A gate is no cell value:
  Dawnstar's view
  makes one up two cells past a town edge (section "Stormhold and Dawnstar: the game's screen"). The floor
  plan is the grid right after the generator; in play the games set and clear only object bits on a dungeon's grid
  (monster 2, bag 4, chest 16), never rock or the special cell (read in Dawnstar's code; in Stormhold's, inferred
  from the listed writers; neither compared with a running game). The hub's people cells are the ones a new
  session starts with.
- Explore > Maps and `classic map export` draw the floor plans as the layout's `travels.interior` layer (`9e0f9b439`),
  one pixel a cell: rock dark, open floor light, value 8 teal, value 32 amber; the hidden layer `travels.game-map`
  draws the same cells in the games' own in-game map colors (section "Stormhold and Dawnstar: the in-game map").

## Stormhold and Dawnstar: the game's screen

`classic screen export <JAR|its folder> --world-entry travels/dungeon/<n> --cell x,y --facing n|e|s|w
[--no-objects] -o <dir>`
(`d71b0ee46`) writes the view area of the game's screen, 176 x 156 (x 0 to 175, y 0 to 155), and a report beside it:
`<stem>_<x>_<y>_<f>_screen.png` and `.txt`, new files only (an existing output is refused; `classic map export` for
these games and Shadowkey overwrites by design: the PNG is rendered whole before it replaces the file, so a failed
render keeps the old one).

- Pictures: Stormhold reads `floor3.png` (36 x 210) and `newwallsnok.png` (144 x 176) loose from the JAR or folder.
  Dawnstar reads `floor3.png` (36 x 210), `floorIce.png` (36 x 180), `wallsr.png` and `wallsi.png` (231 x 176) and
  `gate.png` (90 x 138) from `imgfiles.lmp`'s members, never a loose copy. A missing picture or another size is
  refused. ⚠ The two floor3.png are different files of the same name and size.
- ⚠ Dawnstar picks its art by the VIEWER's map: map 1 (the town) draws every wall in brick (`wallsr.png`) over
  `floor3.png`, any other map in ice (`wallsi.png`) over `floorIce.png`, the rock of the other map seen past an edge
  included. Stormhold always draws `newwallsnok.png` over its `floor3.png`.
- Ten 18-pixel columns, each the nearest rock (Dawnstar: or gate) of its own fixed list of cells, one piece per
  column. ⚠ Dawnstar's 36-pixel front tiles alternate halves column by column, carried across the middle.
  ⚠ Stormhold's left side walls are its right side strips drawn mirrored.
- ⚠ Past a map edge Dawnstar's view CONTINUES into the neighbor, and an empty cell two cells past a town edge shows
  the gate picture; Stormhold's view CLAMPS to the neighbor's border row or column at every distance and has no gate.
- Drawn by default: the monsters, chests and people in view (section "Stormhold and Dawnstar: objects";
  `--no-objects` leaves them out). Not drawn: the status bars, the message box, hit pictures, text, the facing letter
  and the in-game map, and the player states Blind and Troll Thirst / Vampirism. The report names each, with its
  rectangle where known, so that a comparison with a capture can mask it.
- Written from a specification of the games' code (clean room). The written rules were compared with the running
  games: on 2026-11-15 both ran under an emulator, and at 41 positions (Dawnstar 20: the town and map 2, the gate and
  the view through it included; Stormhold 21: the camp and map 2) a picture drawn by an independent implementation of
  the same rules (a script written from the specification, not this code) equals the captured frame in every pixel
  outside the game's overlays (the small map, the facing letter, the status bars, a message box) (Measured).
  `TravelsViewRetailTests.RetailViews_EqualTheCapturedFrames` (opt-in, `RUN_BUCKET_B=1`) compares the app's own
  picture with the digests of those frames. It passed on the build of `d71b0ee46` (the integrator's run of
  2026-11-15), so the app's own picture equals the running games at those 41 positions, outside the overlays
  (Measured). Not compared: other maps, Dawnstar's side gates, the objects it draws (two rectangles of one captured
  monster aside, section "Stormhold and Dawnstar: objects"), anything the picture leaves out.

## Stormhold and Dawnstar: objects

- The object step continues each dungeon's Random after the walls (`TravelsObjectGenerator`, `TravelsWorldObjects`,
  `384650045`): 15 monsters, one on each room's point in room order (a roll 1 to 10 picks a column of the
  level's row of a 37 x 4 type table), then 15 keys 1 to 1,000 sort the rooms (descending, stable) and the first five
  get a chest: its contents, its cell anywhere in the room, its lock byte (tier x 64 + level). Dawnstar 58 draws a map;
  Stormhold 48 + 2 per cell attempt, and map 37's last monster is type 41 with no draw. ⚠ The chest cell retry
  differs: Dawnstar redraws only on bits 8 AND 32 (never), Stormhold on bit 8 (never on the special cell).
- ⚠ Dawnstar makes the objects of all 36 dungeons at load; Stormhold only when a group of dungeons opens (a new game:
  maps 2, 3, 4, 11, 12, 13, 20, 21, 22, 29, 30, 31). Cells, types and locks depend on the map alone, contents also on
  the three tables, none on play; Stormhold's serials of the later groups depend on play and are not shown.
- The three tables the step reads (itemsin.dat, droppeditemsin.dat, monstersin.dat) are read with the map tables; when
  one is missing or does not read, no map gets monsters or chests (the games load all three before any dungeon). The
  hub's people and Dawnstar's four champions need no table.
- Compared: Dawnstar's records (540 monsters, 180 chests, the grids with object bits, the next draws) equal the game's
  own generator run (Measured, by an independent implementation of the same specification; the game's run used a
  stand-in for its one-line random helper, through which the chest room order and the monster types pass);
  Stormhold's item draws for chests 1 to 4 of the 12 first-group maps (48 values) equal the values the running game
  prints in a new game (Measured, same kind), and its monster records, chest 0, lock bytes and serials were not
  compared; in both running games the in-game map shows chests on the rules' cells in map 2 (Measured, TRAVELS-3D
  emulator/COMPARE-MAP.md section 1). Monsters move in play (Inferred, the same file's section 3: in Dawnstar's map
  frames 004 and 006 the rules' start cell (12, 29) shows open floor, and in 006 a monster stands in the cell ahead).
  Whether the app's own code gives those records is the opt-in TravelsObjectRetailTests (`RUN_BUCKET_B=1`): it
  passed in the Mobile session's own build copy (a separate clone, not the integrator's run) at `056ee2b80` with the
  OBL-MARKERS package applied, on 2026-11-15, in a run of every test class whose name holds OblivionMobile or
  Travels: 1,396 passed, 0 failed, 1 skipped (a Shadowkey archive fixture).
- Explore > Maps and `classic map export` (`384650045`): the layer `travels.objects` ("Monsters, chests and people
  (where the game puts them at the start)"), between the doorways and the map names, puts a 3-DIP dot on the middle
  of each object's cell, drawn at every scale and labeled above 16 DIPs a cell (a monster with its type's
  monstersin.dat name, a chest "chest", a person with the name). Three legend categories, each its own switch and
  shown by default: monsters, chests, people (the hub's people and Dawnstar's champions). A map's inspection lists its
  objects (rows Objects, Monsters, Chests, People); an object's inspection gives its record (type and table byte, lock
  byte and contents, the serial, or for Stormhold's later groups why it depends on play). The floor plan pixels stay
  the walls' grid (no object bit is colored); the in-game map layer colors the chests and people as the game's map
  does. When an object table is missing or does not read, only the people are shown, each dungeon's inspection says
  why, and the layout's catalog detail says that no monster or chest was placed.
- `classic screen export` draws the objects in view by the games' slot rules (`384650045`): 13 slots, hiding by rock,
  Dawnstar's first offer wins, Stormhold's guards and last write; far to near, from the games' own pictures (Dawnstar's
  PNGs from `imgfiles.lmp`'s members, Stormhold's loose `.cus` files with their 4-bit channels widened by 17).
  `--no-objects` leaves them out. The report names every object drawn, with its slot, cell and pictures. ⚠ Not drawn
  and named in the report: Dawnstar's monster types 11 to 40 and its champions (its picture loader is not settled),
  and the part of a near Stormhold type 36, 37 or 40 after its missing picture. ⚠ The app still draws the Dawnstar
  slots after a not-drawn monster; the game may draw none of them (its object pass stops at a failing picture), and
  the report says so.
- Captures of one monster in view (Dawnstar, map 2, the player at (15, 29) facing west; Measured) show a figure 36 x 96
  with its top left at (62, 38), where S6-slots-dawnstar puts a whole monster picture in the middle slot, and, with the
  in-game map showing the monster in the cell ahead, a figure from (43, 48) down to row 155, where the rules compose the
  near figure. The pixels inside those rectangles and the other slots are not compared; the report's object block names
  only those two rectangles (its second line's comparison covers the walls and gates). The opt-in
  `TravelsViewObjectRetailTests.RetailViews_WithObjects_EqualTheCapturedFrames` compares the export with objects at the
  41 captured positions, where no object stood; it passed in the Mobile session's own build copy, in the run named in
  the "Compared:" bullet (not the integrator's run).
- The player's cell of `classic screen export` is read from the grid with the object bits: a cell where a monster
  stands at the start is refused, with or without `--no-objects` (the Original Art walk of Explore > Maps reads the grid
  it draws from, so without the Object cards it stands on a monster's or a person's cell). No object stands on a gate
  cell (rooms lie in 3 to
  31), so the gates are unchanged.
- In 3D (Explore > Maps and its headless capture `render classic-world`, and `scene convert` with `--include markers`;
  `384650045`, `TravelsSceneCards`): each object stands as an upright card on the middle of its cell, (144 x + 72, 0,
  144 y + 72), showing the whole picture the game draws for it two cells ahead (its middle slots): Dawnstar
  `ban_male_mid.png`, `ban_fem_mid.png`, `trollmid.png` or `ice_mid.png` by type, the bandit mid pictures for its people
  by the name the game offers, `chestmidclosed.png`; Stormhold its families' mid `.cus` pictures, `wardenmid.cus`,
  `chestmidclosed.cus`. One unit a pixel (a Dawnstar monster card is 96 units high, the wall 138), the bottom on the
  floor, turned about +Y to the camera as Arena's flats; masked where the picture is transparent, point-sampled, and
  unlit but for the fog of the 3D view (`645c3f08c`: while the fog is on a card fades by depth from the eye with the
  rest of the scene; section "Stormhold and Dawnstar: the 3D view"). DERIVED: the size and the standing point. ⚠
  Dawnstar's trolls, ice warriors and champions get cards of the pictures its drawing code names, though its view may
  not draw them (its picture loader is not settled); the diagnostic counts them. ⚠ Stormhold's camp people get no card
  (the game draws them only when straight ahead, composed of parts). An object whose picture the install lacks or does
  not read gets no card. The diagnostic `bmt.travels.object-cards` names each object without a card while its text stays
  within 2,048 characters, then counts the rest (the payload's `objects.notCarded` names every one); a map has it
  whenever the install's object tables read or a card stands, and without either the model is the walls-only one. The 3D
  walk passes through every card; only rock blocks it (since 2026-11-30). No card was compared with anything: the cards
  are this app's presentation. The integrator viewed one native capture with a Dawnstar card in view and its control of
  the same pose with `scene.markers` hidden, in its words: "56814 changed pixels only within the figure's bounds. Both
  were viewed; the card faces the camera with transparent edges and disappears when scene.markers is hidden" and
  "derived scale/placement remain approximate".

## Stormhold and Dawnstar: the in-game map

- No asset holds it: the games draw a heading-up window of 7 x 7 (3 px) or 17 x 17 (5 px) cells around the player,
  live, no fog (Read). Explore > Maps' hidden layer `travels.game-map`, "In-game map (game colors)", draws every
  map's cells whole, north up, one pixel a cell; while checked it supersedes `travels.interior`. It draws no window,
  frame, facing letter or green player cell. In 2D + 3D the compass marks the camera, with Original Art on too
  (Inferred); solo 2D shows no player mark. `classic map export --colors automap` writes the
  layer alone, 5 px a cell.
- The colors (both games, Read): exactly 1 black, exactly 0 white, else bit 2 red (255, 0, 0), bit 4 blue
  (0, 0, 255), bit 8 (204, 0, 255); the center green (0, 255, 0) is the player.
- ⚠ The value rules differ.
  - Dawnstar takes the grid with the object bits: rock first, then any of 4, 16, 32 as 4 with bit 8 dropped (Read;
    a chest on the special cell is blue: Measured at map 2's (17, 24)), else bit 8.
  - Stormhold takes the grid's bit 1, else bit 8, then 4 from its RECORDS: every chest in a dungeon, the present
    people in the camp (rows 0 to 5; the Warden only while he visits). Grid bits 16 and 32 are never read.
  - In Stormhold a camp chest or a dungeon person is not colored blue: the cell shows its base color (black, white
    or 0xCC00FF).
  - A chest record on rock is blue in Stormhold; rock with a chest bit is black in Dawnstar.
- Monsters are never red here. The games flag a monster when it first stands unoccluded in a forward object slot of
  the view (kept through moves and saves, never cleared). The layer shows the objects as the objects layer does (a
  new game, and Stormhold's groups 1 to 8 as the game places them when they open), before any view pass (Read;
  Measured: a Dawnstar monster turned red after it entered the cone).
- Compared with the running games: 2026-11-15 captures, decoded 17 x 17. They were compared with the written rules'
  expectation through the mirrors, not with this layer, and the decoder's counts include the player's cell. Results
  (Measured):
  - Stormhold map 2 at (17, 28) facing north: 255 cells, 0 differ;
  - Dawnstar map 2 at (17, 30) N, (17, 29) W and (16, 29) W: 221, 238 and 238 cells, 0 differ;
  - Dawnstar map 2 at (15, 29) W: 238 cells, 1 differs: (14, 29) is red in the game (a monster seen) and white in
    the rules.

  `TravelsGameMapRetailTests` (opt-in, `RUN_BUCKET_B=1`) replays these windows over the layer's map-2 raster
  without the center (254, 220, 237, 237 and 237 cells: derived). A mirrored or transposed reading, Dawnstar's merge
  with 8 before 4, or unflagged monsters drawn red each fail it. Passed on 2026-12-02 (2 of 2), every
  control failing as stated.
- Not drawn: bags (no port generates one; the game draws every bag blue, all created flagged), the neighbors' cells
  the game's window shows past an edge, the hub's 8-cell layout margin.

## Stormhold and Dawnstar: the actors' pictures

- **The Actors tab lists each game's monsters and people with the game's own pictures, and `classic actors export`
  writes them** (`7235dbce5`; the drawing tables of both games' view code as the specification gives them, through
  `TravelsObjectArt`, which the screen and the 3D view's objects already use). Explore a JAR or its unpacked folder,
  Actors tab: Stormhold's 41 monsters (the 41 rows of its monstersin.dat) then its 6 camp people, 47 rows; Dawnstar's
  42 monsters (42 rows), its 5 town people and its 4 champions, 51 rows. A monster row keeps its record's stats
  (section "Stormhold and Dawnstar: table columns"). A person row reads "Eustacia (person)" and has no record: no data
  file holds the people, so it has FormID 0, the EditorID `PERSON_<row>` and no census changes (440 and 482); its stats
  are its row, its map, its cell (a champion's is its map's special cell), in Dawnstar the string the game offers to
  its view slots, how the game composes it straight ahead, and "from the game's code".
- What "the monster's picture" is: the NEAR figure, the one the game composes when the monster stands in the cell
  straight ahead (slot 1): a body frame, a head frame (Dawnstar's bandit rows; Stormhold's families 0 and 1), then the
  parts the type's flags select, each at its own point of the 176 x 156 view area (Read); Stormhold's type 41, the
  Warden, is his half body, the same half mirrored beside it and head frame 2 of 3 (Read). ⚠ His head sheet,
  wardenheads4bit.cus, is 137 columns wide (Measured), so a frame is 137 / 3 = 45 columns and frame 2 is columns 90 to
  134 (Read); like every part it is copied with only the pixels of its key-color slot left out (Read). Looked at, the
  head is a hard-edged rectangle over the collar: frame 2 holds 2,092 opaque and 653 transparent pixels, and its opaque
  pixels reach both sides of the 45-column window in rows 12 to 59 (Measured on the build's file), so the straight
  sides are the window's cut through opaque art; whether the game shows the head so needs a capture of the Warden
  straight ahead (Open). His half body's last row lands one row below the view area and is cut there (Measured). It is
  the largest and most detailed picture the game draws of a type (Inferred).
  Beside it the MIDDLE and FAR pictures, whole, as the middle and far slots draw them (Read). A person is composed
  straight ahead as a monster type with its own head frame
  (Dawnstar rows 0 to 4, Stormhold rows 0 to 5, Read); Dawnstar's people also have the bandit middle and far pictures
  by the name the game offers; Stormhold draws its people only straight ahead (Read), so they have the near figure
  only. The record's `Id` keys the picture: it equals the game's type, the row index plus 1, on every retail row
  (Measured).
- How a figure is drawn alone: its parts go through the view pass's own part loop (`TravelsFigures.DrawParts`; since
  `7235dbce5` `classic screen export` and the game screen panel call the same lines, with the same output) onto a
  TRANSPARENT canvas the size of the view area, which is then cropped to the pixels whose alpha is above 0. The
  background is left transparent: in the game the figure stands over the walls of its cell, which belong to the cell,
  not to the monster. ⚠ The view area cuts a figure as the game's screen does: Stormhold's type 39 draws its right arm
  at x -5, so only that picture's last column lands (Read); Dawnstar's female bandit row (types 6 to 10, and the town
  people drawn from it) reaches row 156, one row past the view area (picture sizes Measured, points Read; in the game
  that row lies under its panel, Inferred). The test is on the parts' rectangles, not their pixels, and the caption
  then says "A part's picture reaches past the game's 176 x 156 view area; whatever of it lies outside is cut there, as
  on the game's screen." The panel bottom-aligns the frames (a presentation choice, not the game's).
- Compared with the running games: one Dawnstar monster in map 2 (section "Stormhold and Dawnstar: objects"): its
  middle picture's place and size and a near figure's top-left (43, 48) and last row 155 (Measured); the opt-in
  `TravelsActorPicturesRetailTests` checks that the bandit row's near figures (types 1 to 5) start at (43, 48) and end
  at row 155. NOT compared: the pixels inside both rectangles, which monster it was, its head frame, any other type,
  any person; no Stormhold figure at all (no monster stood in a compared view); the widening of a `.cus` 4-bit
  channel by 17 is this port's choice. Every caption with a picture says: "Drawn by the games' written rules from the
  install's own pictures, alone on a transparent background (the game draws it over the walls of its cell); not
  compared with the running game's pixels." Looked at, not compared: the Mobile session looked at the exported
  pictures of seven actors, enlarged: Dawnstar's type 5 (near 73 x 108, the size the rules give), Stormhold's Warden
  (type 41; the mirrored halves meet without a gap or a doubled column), Tunnel Haunt (type 36, body only), Arantamo
  (`PERSON_0`), Eustacia (`PERSON_4`), Trollkin (Dawnstar type 12) and Oblivion mobile's template 10 in its four
  facings;
  nothing else was looked at.
- Rows without a picture or with part of one, each with its reason in the caption and in the export's index:
  Dawnstar's types 11 to 40 are drawn as the drawing code names them, with the loader caveat (`CrosswiseBandsReason`;
  status "drawn; ..."), as the 3D view's cards are (the owner kept that behavior on November 16); Stormhold's types 36,
  37 and 40 show their body only, because the game's table holds no picture for their next part and the game ends its
  monster layer there (Inferred in the specification, not compared with a capture; status "partly drawn: ...");
  Dawnstar's champions (rows 5 to 8) are listed without a picture (`ChampionReason`; "not drawn: ..."); a picture the
  install lacks or that does not read costs only its own frame (a near figure needs every part). Stormhold's type 41
  says "The game gives map 37's last room this type (its boss)." (Read); when Dawnstar's types 41 and 42 appear is
  Open, and their rows say nothing of it. The Warden as a person is not listed: his head depends on his visits.
- `classic actors export <JAR|its folder> -o <dir> [-e <EditorID>]` writes, per actor, `<EditorID>_near.png`,
  `_mid.png` and `_far.png` (Oblivion mobile `_facing1.png` to `_facing4.png`, the four standing facings of section
  "Oblivion mobile: actor templates"), `<EditorID>.txt` (the name, the caption, one stat a line, a column no code reads
  marked "(not read by the game)") and `actors.txt`, one line per actor with its status: "drawn", "drawn; " and a
  caveat, "partly drawn: " and the reasons, or "not drawn: " and the reasons. New files only: every output path is
  checked before any file is written, and a file that already exists at one of them refuses the export (the folder
  itself may exist). Without the app's window it is the only way to look at these pictures.
- Limits: nobody has looked at the panel in the app window; no figure's pixels are compared with a capture. The tests
  passed in the Mobile session's own build copy (both targets, Development analyzer profile; the Full profile and the
  whole default suite not run): without game files 2,488 tests of the
  Travels, Stormhold, Dawnstar, OblivionMobile, ClassicActor, ClassicCommand, accessibility, localization,
  source-contract and SingleFile classes ran, 2,019 passed, 468 opt-in skipped, 1 failed (a source pin of the capture's
  files, which this package does not touch); with RUN_BUCKET_B=1, 1,821 of
  the Travels, Stormhold, Dawnstar, OblivionMobile and ClassicActor classes ran, 1,820 passed, 0 failed, 1 skipped
  (another game's archive fixture). Default suite: TravelsFiguresTests, TravelsActorPicturesTests,
  ClassicActorsCommandTests. Bucket B: TravelsActorPicturesRetailTests.

## Stormhold and Dawnstar: the 3D view

Explore > Maps and `render classic-world <JAR|its folder> -e travels/dungeon/<n> -o <new.png>` show every map, the
town or camp included, in 3D (`513b9fd84`), each map its own scene, built from the map's cells and the install's own
pictures. No file of either game holds 3D data: the mesh is not evidence that the game's art was polygonal.

- Frame: +X east, +Y up, +Z south; cell (x, y) spans X 144 x to 144 (x + 1) and Z 144 y to 144 (y + 1). ⚠ No column
  flip (Arena's column 0 is its east edge; these games' x 0 is the west). The layout map and every scene share one
  world mapping (144 units a cell), so a focus carries between the 2D and the 3D view; a map's model stands at its
  layout offset, a map beyond its passages where the game's step enters it (below; across a hub edge that is 8 cells
  from where the layout map draws it, so a focus there lands 8 cells off).
- DERIVED: 144 units a cell (the face two cells ahead spans eight 18-pixel columns); the wall height is the opaque
  rows of that face's tile on the install's own sheet (Dawnstar 138, Stormhold 140); the eye where the faces two and
  three cells ahead would meet (Dawnstar 107.3, Stormhold 112); the horizon row, the wall's first row plus the wall
  height less the eye height (Dawnstar 38.667, Stormhold 36, of 156: the upper quarter). ASSUMED: 2 m a cell.
- ⚠ **Walls since `92d4b7f3d`** (rule bmt.travels.wall-face/2, `TravelsSceneArt.WallFaceOf`; DERIVED; the owner's
  review of November 20: walls cropped and sheared, a seam at the left edge): a wall face draws the game's SIDE wall,
  the pieces it draws beside the corridor one to four cells away, flattened by this app. On a brick sheet (Stormhold's
  `newwallsnok.png`, Dawnstar's town `wallsr.png`) the tile is flattened by its own edges (`TravelsSceneEdgeWall`,
  recipe bmt.travels.edge-flattened-side-wall/2 since November 29, 2026): the top and bottom edges are fitted on the
  columns the picture does not clip, a strip is resampled evenly in 1 / height, the three mortar lines are leveled, and
  the tile is one brick period from a vertical joint (Measured on retail: Stormhold 70 columns, Dawnstar's town 73).
  Its darkening along the wall is taken out by ONE fitted line per color channel (each measured column's mean against
  its fitted height, least squares, fitted four times without the columns a joint darkens), toward the nearest wall's
  color, the gains grouped so the tile keeps at most 256 colors (the fog's palette needs that). The dark outline the
  art draws along the wall's top and bottom has one thickness on the SHEET, so on the strip it is thicker where the
  wall was drawn smaller: the tile gives every column the thickness of its nearest quarter (Measured on retail:
  Stormhold 3 rows at the top and 5 at the bottom of 174, Dawnstar's town 2 and 5 of 173), reading the outer course
  again between a column's own outline and its mortar line; a column where a joint meets the edge is left as drawn.
  Recipe /1 scaled each column by its OWN mean, which brightened every column that holds a joint until its bricks
  washed out, and kept the outline as stretched; the owner, November 29: "The seam in Stormhold still noticably loses
  saturation, and the top and bottom seems to be skewed slightly as the dark brown border doesn't run the whole
  length." Drawn 2 times a cell (bmt.travels.wall-repeat/2). Every texel is a pixel of the sheet scaled per
  channel; the columns nearest the viewer, which the picture clips, are not used. Dawnstar's ice (`wallsi.png`) draws
  no brick courses and is flattened between its own edges (`TravelsSceneIceWall`, recipe
  bmt.travels.flattened-ice-wall/1); it is its own brightness reference, so with the fog it draws about 1.22 times
  brighter than the game's front faces at the same distance (Measured on the retail sheet). Under the Game lens a brick
  face's own picture is the brick-lines tile instead (bmt.travels.flattened-side-wall/1, two brick periods, repeated
  once); at full strength the dungeons' sheet (Stormhold's brick, Dawnstar's ice) draws an atlas of the face's picture
  and the side art, while Dawnstar's town (`wallsr.png`) keeps the brick-lines tile alone (the Game lens switch, below).
  The image's reason, the geometry text, the `bmt.travels.flattened-wall` diagnostic and the payload's `wallFace`
  (`draws`: `edges` or `brick-lines`, and `edges` with the edge tile's numbers) name the tile drawn. The two bullets
  below describe the faces of before (rule /1): the strip two cells ahead, and Dawnstar's far wall.
- Walls before `92d4b7f3d`: Dawnstar its far wall (the next bullet; until `afedc86d9` the face two cells ahead,
  `wallsi.png` x 0-35, the town's `wallsr.png`), Stormhold `newwallsnok.png` x 18-35, repeated 4 times across a face in
  both games (`15f240509`; DERIVED, rules bmt.travels.wall-repeat/1 and bmt.travels.wall-face/1, approximate). The games
  draw no one width: one to four cells ahead a front face fills 10, 8, 6 and 4 columns of 18 pixels. Stormhold draws one
  18-pixel strip a distance (four strips of `newwallsnok.png`); Dawnstar draws its 36-pixel tile one half a column one
  and two cells ahead (5 and 4 times), another 36-pixel tile three cells ahead and an 18-pixel strip four cells ahead. 4
  is the count of columns both fill four cells ahead; before `15f240509` Stormhold's strip repeated 8 times, the count
  two cells ahead, which drew tall thin bricks. Point-sampled, transparent pixels kept, faded by depth while the fog is
  on (below). A person's cell (32) and the special cell (8) are floor; only rock blocks the 3D walk (since 2026-11-30).
- ⚠ **Dawnstar's wall faces draw the game's far wall** (`afedc86d9`, `TravelsSceneArt.WallFace`; DERIVED,
  rule bmt.travels.wall-face/1; the owner's review of November 16, point 1): the picture the game draws for a front
  face four cells ahead (piece 3), its 18 sheet columns in the rows every one of them fills, taken where more than
  half of those columns are opaque on exactly those rows and transparent on every other row; else the install is
  refused, the refusal naming the columns. On the retail sheets (Measured; the opt-in `TravelsSceneRetailTests` pins
  them with their pixels' digests): `wallsi.png` x 72-89, rows 24 to 87, and the town's `wallsr.png` x 72-89, rows 25
  to 88 (its row 24 is transparent in 17 of 18 columns and is left out), each 18 x 64 and opaque, so a texel is 2
  units wide and 138 / 64 = 2.156 units tall (Inferred arithmetic). Why: the face two cells ahead, shrunk four cells
  away by point sampling, shows fine light streaks where the game shows its far wall, a drawing of its own
  (Measured: on ice it correlates 0.28 with the face two cells ahead shrunk); on captures of a trial build looked at
  by the Mobile session (TRAVELS-3D/d9/MEASURE.md section 7), a wall four cells ahead drawn with the far strip looks
  like the game's far wall. Nearer walls draw it too: without the fog they are its deep blue at every distance (the
  trial build showed it), where the game's near walls are light ice; the fog brightens them by the art's own ratio
  (below). Everything else stays the face two cells ahead's: the wall height, the eye, the horizon, the closing
  faces, the gate's columns and the floor and ceiling tiles. A Dawnstar model's image and material 0 are the far wall
  (opaque, so material 0 is no longer masked), its native row gains `wallFace` (the payload's `wall` stays the face
  two cells ahead), and the Inspection panel's 3D model gains the row "Wall picture" (the cut, the piece, the four
  repeats and the rule). ⚠ Stormhold is unchanged: its far strip draws the same four brick courses as its strip two
  cells ahead (Measured: correlation 0.70), so its walls keep the strip two cells ahead. Applied to Stormhold's sheet
  the rule finds the far block one column LEFT of the game's cut, x 53-70, rows 24 to 88 (the game's cut x 54-71
  carries the side kite's column 71, opaque only in rows 32 to 56); that step left is tried for Stormhold only (on a
  Dawnstar sheet it would mix pieces 2 and 3). The opt-in retail test cuts that block; the model does not draw it.
  Whether Stormhold should is the owner's question; the answer changes one arm of `TravelsSceneArt.WallFacePieceOf`.
- ⚠ Past a map edge: rock beyond (or no neighbor) is a wall. Beyond a passage the 3D view shows the next map
  (`15f240509`, `TravelsSceneNeighbors`), flush where the game's step across that edge enters it, in its own art and
  with its own cards; neither map draws a closing face there. ⚠ At a hub edge that is 8 cells nearer than the layout
  map puts it (the layout keeps the hub's 8-cell margin, the step crosses none), so around the hub two dungeons on
  neighboring edges overlap 8 x 8 cells at their corners. Measured over the 36 grids of each game
  (TRAVELS-3D/d6/hub_corner_overlap.py, its output hub-corner-overlap-out.txt): in Stormhold's camp scene no cell is
  open in both maps of a corner; in Dawnstar's town scene three corners hold open cells of both maps, and two cells
  are open in both (map 20's (30, 3) and (30, 4), which are map 11's (3, 30) and (3, 31)). Only the maps directly
  beyond the shown map's passages are shown (the game's view reads at most 4 cells past an edge and its in-game map
  8); their own far passages keep what the edge rule gives them there: a CLOSING FACE showing the background rows
  behind a face two cells ahead, or a gate where Dawnstar's rule gives one (the town's passages, and a dungeon's
  passage into the town such as map 2's south edge). ⚠ This is the neighbor MAP, not the game's picture across an
  edge, which classic screen export draws (Dawnstar continues into the neighbor's cells, Stormhold repeats the
  neighbor's border cell). Dawnstar's gate stands ON the map edge, one cell nearer than the game draws it; its
  transparent pixels, if any, show the next map. The world view loads such models under keys like
  `travels/dungeon/2/open/5/0`; a map beyond whose edge facing the shown map does not lead back (none in retail: all
  80 links are reciprocal) is drawn open there too, reading the shown map's cells past that edge (keys like
  `travels/dungeon/3/open/4/4/from/2`, design d20 D17), so a wall stands only where the shown map's cell is rock; a
  model export is one map alone, its closing faces kept. No neighbor in 3D was compared with a game: the placement is
  this app's presentation of the step.
- Floor and ceiling (`15f240509`): DERIVED tiles, one a cell (recipe bmt.travels.background-unprojected/1), not the
  game's floor. The games have no floor or ceiling picture: they draw one background picture (`floor3.png`;
  Dawnstar's dungeons `floorIce.png`) that never moves. With a lens of 288 pixels a cell from the back edge of the
  player's cell, each of a tile's 108 rows takes the background row that lies 2 to 3 cells ahead at its depth
  (Stormhold: floor rows 110 to 147, ceiling 17 to 8; Dawnstar: 110 to 145 and 18 to 8), the picture's 36 columns
  three times across the cell, row 0 on the cell's north edge, as for a viewer facing north. Since `92d4b7f3d` the
  drawn tile is evened (recipe bmt.travels.background-unprojected-evened/2, `TravelsSceneLook.Evened`): the near half
  of those rows followed by its mirror image, each row evened by one brightness gain capped per texel so no channel
  passes 255 (the hue kept), and every other row of cells mirrored, so the picture's darkening with distance does not
  repeat as a gradient and neighboring tiles meet on equal rows (before, not evened out, the shading repeated cell by
  cell). The ceiling tile spans only 10 or 11 picture rows. The Inspection panel's Floor and ceiling row names both
  recipes.
  In `scene.terrain` and `scene.ceilings`, both drawn, each with a switch; images `bmt.travels.unprojected-tile`,
  36 x 108, diagnostic `bmt.travels.derived-floor-ceiling`. The flat colors of before
  (bmt.travels.background-beside-reference-face/1) are still measured, not drawn.
- Camera (`15f240509`, refitted in `9a78bc30a`, `TravelsSceneCamera`; DERIVED, rule
  bmt.travels.matched-camera/2, not the game's camera; the owner's review of November 16, point 3): the games have no
  camera; they draw a front face one cell wide 180, 144, 108 and 72 pixels wide one to four cells ahead and leave a
  36-pixel opening at the far edge of the fourth, linearly, which no perspective lens reproduces. The focal length f
  (`TravelsSceneCamera.FocalPixels`) is the least-squares fit of f x 144 / (144 k - 25) to those 144, 108, 72 and 36
  pixels at k = 2 to 5 cells from the start cell's back edge, computed in code from named constants: about 267.3
  pixels a cell, spanning 2 atan(78 / f), about 32.5 degrees, over the game's 156 view rows (rule /1: 288 pixels a
  cell, 30.3 degrees); each scene states it (Shared's default is 60). The floor and ceiling tiles keep their own
  288-pixel lens (the bullet above). The start eye stands 25 units inside the start cell's back edge (the walk body's
  24 plus one). The start direction turns LEFT by atan((90 - 88) / f), about 0.43 degrees, because the game's ten
  18-pixel columns center its faces on x = 90 of its 176 view columns (the eye does not move with the turn), and it
  looks down by atan((78 - horizon) / f) (Dawnstar 8.371 degrees, Stormhold 8.929, Inferred from the horizons above;
  rule /1: 7.8 and 8.3); the Inspection panel's Camera row states the lens, the turn and the tilt. So a level
  ray meets the frame on the horizon row (a tilt keystones the frame where a lens shift would not). After the start
  the camera is free: walking stays level. Each scene also states the game's view shape, 176 / 156 (`079aea7e1`,
  `TravelsSceneCamera.PreferredAspectRatio`): Explore > Maps frames the 3D picture in it by default, black bars at the
  sides (above and below in a narrower view), and the switch "Game's frame" under the View choice of the side panel's
  Settings (shown while 3D is chosen) fills the view instead, for the app's run; `render classic-world` frames the
  same way unless `--fill-view` (its receipt's `request.aspectRatio` is the framed rectangle's, 1218 / 1080 at the
  default 1920 x 1080, and `request.preferredAspectRatio` the scene's 176 / 156, or null; since `906fe97da` also
  `request.framingPolicy`, source-aspect or fill: render-and-capture.md). A scene of any other game
  states no shape and fills the view. The frame is the game's shape; the picture inside it is derived. Unframed, a
  wide window shows more to the sides than the game's 176 columns. Nobody has looked at the frame in the app window.
- **The camera was fitted by overlaying the 3D view on the game's screen** (TRAVELS-3D/d9/MEASURE.md; Measured): the
  share of the view's 27,456 pixels where exactly one of the game's screen and a walls-only 3D capture shows wall, over
  five cells of map 2 facing north (an open corridor and a wall one to four cells ahead). Rule /1's camera: 8.29
  percent in Dawnstar and 5.13 in Stormhold (section 3). The fitted camera, on a trial build of the Mobile session
  with the eye where the start rule puts it: 7.36 and 4.43 (section 7, camera K1); lenses of 255 and 280 pixels a
  cell measured 7.83 and 5.01, 7.56 and 4.41, and a tilt that centers the face two cells ahead on the game's rows 7.50
  and 4.33. A level lens of 288 with its eye ON the back edge and its middle on column 90 measured 6.96 and 3.86
  (section 4); the pinned Shared cannot state it (no lens shift, and the eye is the walk body's center). On the
  committed build, measured the same way: 7.36 percent in Dawnstar and 4.43 percent in
  Stormhold. The measure sees outlines only: not the size of the bricks inside them, the colors or the floor. No lens
  reproduces the wall ONE cell ahead, which the game draws 180 pixels wide and this lens about 323 (267.3 x 144 /
  119, the face 119 units from the start eye; Inferred).
- ⚠ **The fog since `92d4b7f3d`** (rule bmt.travels.distance-fade/2, `TravelsSceneShade`): the level is keyed to the
  width w that the scene's lens (F pixels a cell, `TravelsSceneCamera.FocalPixels`, about 267.3) gives a face one cell
  wide at view depth d, w = F x 144 / d: 1 for w at or above the game's 144 pixels, B2 / B1 at 108, B3 / B1 at 72 and
  0 at or below 36, linear in w between. In depth: 1 to F, B2 / B1 at 4 F / 3, B3 / B1 at 2 F and black from 4 F
  (about 1,069 units, 7.4 cells), not linear in depth between. The row table holds one row for each 4 units of depth to
  the first row at or past 4 F. A flattened brick wall is evened toward B1 (its P near 1); a flattened ice wall is its
  own reference (divisor 1). The rest of this bullet describes rule /1, whose stops were fixed depths (288, 432, 576
  and 720 units) and whose table held 181 rows.
- **The fog is a fade to black by depth from the eye, built from the install's own art** (`645c3f08c`,
  `TravelsSceneShade`, `TravelsSceneFade`; DERIVED, rule bmt.travels.distance-fade/1 until `92d4b7f3d`; the owner's
  review of November 16, point 2). ⚠ The games have no fog or light: they draw a front face in the art of the face two cells ahead one
  and two cells ahead, a darker picture three cells ahead (piece 2), a darker one four cells ahead (piece 3) and
  nothing past the far edge of the fourth cell; the fog stands in for that, it is not the games'. B1, B2 and B3 are
  the mean of 0.299 R + 0.587 G + 0.114 B over the opaque pixels of pieces 1, 2 and 3 as the game cuts them on the
  map's wall sheet, measured when the art is cut (no ratio is a constant in the source). The level is 1 to 288 units
  of view depth, B2 / B1 at 432, B3 / B1 at 576 and 0 from 720, linear between. On retail (Measured, pinned by the
  opt-in `TravelsWorldFadeRetailTests` from values worked outside the code): `wallsi.png` 0.8122 and 0.6299,
  `wallsr.png` 0.9702 and 0.6855, `newwallsnok.png` 0.8071 and 0.5615. A surface's factor is the level over P, the
  brightness of the picture it draws over B1: P is 1 for every surface but Dawnstar's far wall (ice 0.6299, brick
  0.6854, Measured), so a picture shows its own colors at the depth where the game draws it, and Dawnstar's nearer
  walls are its far wall brightened, about 1.59 times on ice up to 288 units (Inferred: 1 / 0.6299), each channel
  clamped on its own. ⚠ The stops are depths from the eye, which stands 25 units inside the start cell's back edge:
  from the start eye Dawnstar's far wall four cells ahead, at a depth of about 545, is drawn at about 1.06 times its
  colors (Inferred). ⚠ The depth runs along the camera's tilted forward axis (planar, Shared's view depth term): a
  far face's top is a little brighter than its bottom, and the fade moves when the view pitches.
- How the fog is drawn: every picture of a Stormhold or Dawnstar model (walls, closing faces, gates, floor, ceiling,
  object cards, and the same in the maps beyond the passages) is drawn twice, the plain copy (the materials and images
  of before, unchanged) under the layer set `travels.fog.plain` and a faded copy under `travels.fog.faded`, each the
  one set of its own exclusive group, so neither is listed under Layers; the floor, ceiling and object card switches
  turn both copies off. The world adapter opens the scenes with `travels.fog.plain` turned off, so the fog shows in
  Explore > Maps and in `render classic-world`. A faded picture is a palettized copy with a Shared palette light
  program: a row table of 269 rows, one for each 4 units of the program's view depth (row 268 the eye, row 0 the depth
  1,072 and beyond, just past the black stop 4 F = 1,069.24; rule /1's table had 181 rows and ended at 720), of 15-bit
  X555 color codes, each channel scaled, rounded half up and clamped to 255 on its own, then held in 5 bits. ⚠ So while
  the fog is on every channel keeps 5 bits (a picture's 134 shows as 132, its 249 as 255); with it off every color is
  exact. A picture of more than 256 colors stays unshaded in the faded copy, and the Fog row and the fog diagnostic name
  it ("not faded"). One palette light environment a source covers every wall sheet of the install and the card pictures
  its maps name (id `bmt.travels.distance-fade/` and 16 hex digits of its content). Not drawn: the ice's far colors,
  which move toward a deep blue (Measured), not toward black; the background picture's own painted floor gradient. The
  model's fog diagnostic (`bmt.travels.distance-fade`) and payload (`fog`) state the curve; the scene's Inspection gains
  a Fog row.
- **The Fog switch** (`38de625dc`): Explore > Maps' side panel (Settings) shows "Fog" under "Game's
  frame", on by default and shown exactly when that switch is (hidden while Original Art shows), its tooltip "A fade
  to black with distance, fitted to how the game darkens its far walls; off shows the pictures unshaded." Off shows the
  plain copy and hides the faded one (two layer set calls, the camera kept, nothing read again); the state lasts for
  the app's run. The Inspection panel's Fog row gives the sheet's curve, "(derived, bmt.travels.distance-fade/1; not
  the game's: it has no fog)", and ends "the Fog switch under Game's frame turns it off". `render classic-world
  --no-fog` draws the plain copy (render-and-capture.md). The Original Art mode is untouched. ⚠ No fog in `scene
  info`, `scene convert` or `classic screen export`: their sources open without a palette light environment.
- **The Game lens switch** (`92d4b7f3d`; the owner's ruling of November 20: the switch is enough, no per-frame blend):
  Explore > Maps' side panel (Settings) shows "Game lens" under "Fog", off by default, shown exactly when Fog is. On,
  the install is opened again with the game's own depth scale at full strength (`TravelsGameLens`, rule
  bmt.travels.game-lens/2; Shared's palette light depth scale and art map): walls shrink by the game's fixed step a
  cell, as the game draws them, and the map opens again in 3D at the lens spot nearest the 3D eye (since 2026-12-01,
  `TravelsLensCarryRules`: a cell's middle less 47 units along the facing, level and facing a side, in a cell the game
  lets the player stand on, in the shown map or a map beyond its passages drawn with the same art; the scene's start
  pose when none lands), a spot the game puts the player, so the view looks close to the game's screen there; off, the
  view is a true perspective for free roaming, opened again at the exact camera the lens had. The switch keeps the
  camera's motion mode and the 2D + 3D split view (the carry, read before the switch changes Fog or frame, waits for the
  reopened source's scene on the same entry and is dropped when another entry is chosen or its scene becomes ready
  first). ⚑ The lens EASES with the pose (design d20, Shared's palette light lens control; Mobile's P3, 2026-12-09): the
  lens scene carries its spot (`TravelsGameSpot`, rule bmt.travels.game-spot/1) as `WorldSceneDocument.PaletteLightLens`,
  and Shared's route evaluates it each frame at the camera's eye into a fade, an ahead axis and an art fade. At a spot
  the game puts the player the scale is full; it eases to a true perspective by a 15-degree turn, a 10-degree look up or
  down, 36 units to the side or 25% of the eye height up or down (plateaus 0.5 degree, 0.5 degree, 2 units, 2 units).
  The game's own background (`TravelsGameBackground`) shows behind the walls at the spots; the floor and ceiling stay
  on (only the plain fog set is hidden, `ClassicWorldSource.HiddenLayerSets`; the floor and ceiling layer sets are no
  longer turned off) and are the route's lens doors (`ScenePaletteLightProgram.LensDoor`, their faded parts only): they
  show through a 4 x 4 dot pattern as the lens eases, and fully where it has eased away. The side art dissolves the same
  way, gone by 24 units along the facing or 8 to the side or up or down. Explore > Maps and `render classic-world`
  alike; a capture records the state it drew with as `paletteLight.lens` (render-and-capture.md). While the lens is on, Fog and Game's frame are on and cannot be changed (the scale draws through the fog's
  faded copy only, and the background is the game's 176 x 156 view); turning the lens off gives back the user's own Fog
  and frame choices (since 2026-11-30, this app's reading of the owner's "just a toggle"). The Inspection panel gains a
  Game lens row, and under the lens its Camera row gives the game's level view and its Floor and ceiling row the game's
  background. `render classic-world --game-lens <strength>` (above 0, at most 1) draws the same headless; it refuses
  `--no-fog`, `--fill-view` and any other game (render-and-capture.md). The GUI switch is fixed at strength 1.
- ⚠ **The lens's side art** (recipe bmt.travels.lens-side-art/1, `TravelsSceneLensArt`, `TravelsGameLensArt`; the owner,
  November 29, of Dawnstar: "Yes, follow the game", and of Stormhold under the lens: "The seam in Stormhold still
  noticably loses saturation, and the top and bottom seems to be skewed slightly as the dark brown border doesn't run
  the whole length."). Until then the lens read a tile this app flattened and evened and darkened it again by the fade:
  a brick wall's far piece lay outside the tile and faded gray, its outline did not follow the wall's edges, and
  Dawnstar's ice was not read at all. At full strength a side wall within four cells now reads the game's OWN screen:
  the compositor draws a straight corridor, and its side walls are laid out for Shared's art map (unchanged; one art map
  an environment). The screen column is the art map's column (sheet mapping 0 and 1); the point and the slopes are where
  the lens itself draws the right wall's edges (from `TravelsGameLensRows`), the slopes widened by a tenth of their
  range above and below (`SlopePad`): so the wall's silhouette lies a twelfth of the art's height inside its first and
  last rows in every column, and the rows outside it repeat the edge row. The right wall has one range of distances; the
  left wall is read through a mirror column moved right by 48 (90 + 48), which puts it 96 columns further out: its own
  art (Dawnstar draws its left walls from columns 158 to 229 of their sheet, which are NOT the mirrored right wall:
  Measured, 5,877 of 12,672 pixels differ on wallsi.png; Stormhold's are the right strips mirrored, and its screen is
  read all the same). Between the ranges the art is black, where a left wall past the fourth cell lands, and black for
  four columns past the right wall's far column, where a right wall just past it lands. A wall face draws one image, so
  the image is an ATLAS: its left half the face's ordinary picture (each texel repeated, an ordinary read unchanged),
  its right half the art; a wall face spans u 0 to 0.5 (`TravelsSceneMetrics.WallSpan`), and the art's colors take
  palette entries of their own whose rows of the fade's table do not fade (`TravelsSceneFadeTable.Codes`, unfadedFrom):
  the game's pictures hold their own darkness; in the table's first row (fade depth 1,072 and beyond, just past the
  black stop at the far edge of the fourth cell) they are black. Between the black stop and that row a side wall's last
  column still shows unfaded for under 0.05 of a game column (Inferred: at most one pixel column of a 1920-wide
  capture). The art half's first and last twelve columns are GUARD columns that hold the ordinary picture: a face's own
  coordinate reaches the boundary at its edge and, without them, read the art there (one bright pixel column down the
  edge of a wall face, builds 054 and 055); under multisampling Shared's lens coordinate is also read up to 0.375 of a
  pixel outside a face (it has no centroid), which twelve columns cover while the narrowest face the lens draws unfaded
  (the one-cell front face at the far edge of the fourth cell, 36 game pixels, fade row 1) is about 42 device pixels
  wide or more (a 3D pane about 185 pixels tall; Inferred); the art's near distances are padded by 6.5 columns so that
  no side wall reads them (`NearPad`), and an art whose black past the right wall's far column is narrower than the
  guard is refused. Inside a screen column the rows run between the column's own first and last wall row, fitted to the
  lens's two lines, so the outline sits at the silhouette along the whole wall; the lines are one fit over the wall, so
  a pixel near the viewer can read a row a few above or below its own, and a column the screen clips reads each row at
  its own screen row. Measured on retail against the game's own corridor screen (`TravelsGameLensArtRetailTests`, build
  057): Stormhold's art 1,183 x 1,050 texels (atlas 2,366 x 1,050, palette 213 entries, 20 of them the art's), 14,391
  side wall pixels, 12,192 read their own pixel, all the promised row, at most 2 rows from their own, and 220 of 220
  silhouette points read the outline; Dawnstar's ice 1,350 x 1,056 (atlas 2,700 x 1,056, palette 109, 59 the art's),
  13,976 pixels, 11,350 their own, at most 5 rows off, 228 of 228. NOT covered: below full strength the side art is not
  read (the scale blends coordinates, which an atlas cannot follow): Stormhold's side walls read the brick-lines tile
  through its art map, moved that share of the way, as before, and Dawnstar's ice, which has no such tile, keeps its
  ordinary coordinates; Dawnstar's town (wallsr.png) keeps its lens picture, since the one art map reads the dungeons'
  sheet; at the four facings a front face reads the ordinary half and fades as before; a side wall past the fourth cell
  draws black (the art's black, or the ordinary half faded to black), as the game draws nothing there; a wall beside
  another row of cells than the eye's reads the art of its screen position, unfaded (the game cannot draw such a wall at
  all). The table's X555 output keeps 5 bits a channel, for the art as for everything else under the fog. `render
  classic-world --game-lens` refuses `--fill-view` (exit 1): unframed, the view shows columns beyond the game's 176,
  where the right wall of the eye's own cell would read the art's black. The Inspection panel's Game lens row, the wall
  diagnostic and the fog diagnostic name the side art only where the fade's art map reads it
  (`TravelsSceneFadeSheet.ReadsSideArt`); without an art map (no fade, or the fade made none) the row and the wall
  diagnostic say it is made but not read. ⚠ Open (a review of November 30, 2026, Inferred from the code, not seen in a
  capture): a camera turned off the four facings gives a front face a depth that runs across the screen, and Shared's
  shader then applies the art map to it as well (it applies the map to every face of the image whose depth changes
  across the screen), so the end wall shows black runs and side wall art; a fix needs Shared (asked of Foundation).
- **The Export panel** (the owner's ruling of November 24: "Yes, add GUI export"; `ClassicTravelsExportPanel`,
  `TravelsExportActions`): Explore > Maps' side panel tab Export, for a Stormhold or Dawnstar map, offers "Export the 3D
  model (GLB)…", "Export the 3D model for Blender…", "Save the floor plan (PNG)…" and, in 3D, "Save the game screen
  (PNG)…"; the layout entry offers the floor plan only. Each runs the command line's own route with the same inputs:
  `scene convert <install> -e travels/dungeon/N --include markers` (default layers with the object cards; the save
  dialog replaces an existing file), `classic map export --world-entry travels/dungeon/N` into a chosen folder, and
  `classic screen export` at the place the Game screen panel shows (map, cell and facing; new files only, an existing
  output refused in the export's own words). The Blender package needs Blender, refused by the writer's own preflight
  without it. One export runs at a time; a new entry cancels it. Nobody has used the panel in the app window yet.
- A refused fade: when its tables exceed one palette light environment's bounds (4,096 tables or 32 MiB; the opt-in
  retail test asserts that retail stays within them), the source draws every scene without its fog for its life, and
  the scene always opens. The Fog row then reads "none: " and the refusal, and the model's fog diagnostic names it;
  the model declares no fog layer set, so the Fog switch is still shown and changes nothing (Inferred from the pinned
  presenter, never seen); `render classic-world` still records `request.distanceFade` "on" (the request), and what
  was drawn is in the receipt's palette light block.
- Background (`645c3f08c`, `TravelsWorldSceneBuilder.FrameClear`; DERIVED): every Stormhold and Dawnstar scene
  states a black screen background, with the fog on or off ("black: past the fog's end the games draw nothing
  (derived)"): black shows past the fade, through transparent wall texels and past a map's open edges with no
  neighbor, where the viewer's own clear color showed before.
- Not seen: nobody has looked at the far wall, the fog or the Fog switch in the app window; the Mobile session looked
  only at captures of a trial build, which had no fog (MEASURE.md section 7). The wall and camera packages were built
  together in the Mobile session's own build copy (at `cfa1c38e5` with the Shared pin `0a7c7b7d`; build.ps1 -Full
  -AnalyzerProfile Development, both targets, 0 errors): the two Travels test namespaces 268 tests, 0 failed, 38
  opt-in skipped; with `RUN_BUCKET_B=1` 266 passed and 2 failed, the far wall's three first-run digests, then pinned
  from that run and checked against an independent hash of the same picture rectangles. The fog package was built on
  them (at `7144e2501`, Shared `c1853e94`, the same profile, 0 errors): the two Travels namespaces 289 tests, 0
  failed, 40 opt-in skipped; with `RUN_BUCKET_B=1` 289 of 289 passed.
- Start: the hub's new-game cell (Dawnstar (9, 9) facing north, Stormhold (9, 10) facing north, where both running games
  started a new game on 2026-11-15); a dungeon's return doorway cell on the edge facing in, else the onward one. The
  camera walks freely (the game steps a cell and turns a quarter); only rock blocks it (the owner's rule of 2026-11-30:
  people never do), while the scene's start stands only where the game lets the player stand. Every scene walks into
  each map it shows beyond a passage, whether or not that map's edge leads back, where the step would; where the step
  puts two maps beyond neighboring edges of the town or camp into one 8 x 8 square, the walk enters neither. Near a
  passage of a walked map that leads where the scene does not walk (in Walk mode, outside Original Art), the viewer
  opens that map's entry with the camera moved through the map's place, its motion mode and the split view kept
  (`TravelsWalkHandOff`, design d20 D25); the 3D view is blank while that entry loads (its time is logged as 'Doorway
  hand-off into ...'), and a map whose scene does not show sends the view back to the map left.
- Objects (`384650045`): the monsters, chests and people stand as upright cards on their cells, in `scene.markers`
  relabeled "Object cards" since `056ee2b80` (section "Stormhold and Dawnstar: objects"). Not in the model: bags and
  items; the neighbor maps stand beside it in the 3D view only (above). An install whose view pictures do not read
  offers 2D only, and each map's detail says why (`no 3D: ...`).
- Game screen (`15f240509`, `TravelsScreenFollower`, `ClassicGameScreenPanel`): in a map's 3D view, Explore > Maps'
  side panel (Settings) shows the picture `classic screen export` writes, objects drawn, at the game position
  nearest the 3D eye where the game lets a player stand (since 2026-11-30, `TravelsGameSnap` with the game's full
  refusal of rock, a person or a monster, whatever the Object cards show: among the cells of the shown map and the maps
  beyond its passages, where two of those cover the same cells at a corner of the hub the east or west one, as the
  game's cell read past a corner takes the x edge first, the cell whose canonical eye for the nearest of the four
  facings is nearest the eye in the level plane) and that facing, enlarged by the largest whole factor that fits (at
  most 16), point-sampled, with one line naming the map, the cell and the facing. It reads the eye four times a
  second and draws again only when the snapped place changes, so it never shows a refusal for what the cell holds; it
  shows no place only for an eye that is not finite or when no cell of those maps lets a player stand. Before
  2026-11-30 it took the cell the eye stood in and showed the export's refusal there.
  `classic screen export` computes through the same Core type (`TravelsScreenWorld`), its output unchanged. Nobody
  has looked at the panel: no window or capture of it has been run.
- Original Art (named Faithful until 2026-11-30; `f3efe96ab`, `TravelsWalker`, `TravelsFaithfulWalk`,
  `ClassicFaithfulWalkView`): for a Stormhold or Dawnstar map with a 3D scene, Explore > Maps' view selector offers
  "Original Art" and "2D + Original Art" beside "2D map", "3D scene" and "2D + 3D" (since Mobile's P5, 2026-12-09:
  Shared's scene cover mode, design d20 4.2, `TravelsCoverSwitch`; refused while a doorway hand-off is pending; before,
  the side panel's Settings offered View: Original Art or 3D, and the choice lasted for the app's run). The host keeps
  the cover across an entry the walk opens, or one opened in 3D, and drops it for an entry opened in 2D and when the
  source closes or reopens (the Game lens switch). Original Art covers the 3D view
  with the picture `classic screen export` writes, the game's screen as its written rules draw it (section "Stormhold
  and Dawnstar: the game's screen": its walls, floor and gates equal the running games at 41 positions of the town or
  camp and map 2; the objects it draws were not compared; the status panel, the overlays and the in-game maps are not
  drawn), enlarged by the largest whole factor that fits, point-sampled, for a walk moved by the games' step rules
  (TRAVELS-3D S5 2.1, 2.3, S7): W or Up forward, S or Down back, A or Left and D or Right a quarter turn, and Shift with
  A or Left (D or Right) a sidestep left (right), the owner's keys of 2026-11-30 (Shift does not change W, S, Up or
  Down; Q and E are not taken, for the owner's reason, quoted: "I think q and e already have functionality in the
  NetImmerse / GameBryo / Creation Engine games."; nor are the games' digit keys), and six buttons. A held key does not
  repeat, as in the games (S7 1.3: neither game overrides the repeat handler, Read; that the platform's own does
  nothing, Inferred). A step across an edge enters the map the row names, the facing kept, the cross coordinate moved by
  8 between the hub and a dungeon; a forward or back step onto the special cell sends the walk to the hub (Dawnstar (13,
  6) facing west, Stormhold (12, 14) facing north; a sidestep onto it ends there facing west in Dawnstar and turned back
  in Stormhold, S7 1.2 finding K1, Inferred). ⚠ Where the game would fail (an edge whose row names no map, a cross
  coordinate outside the map beyond) the app refuses the step. Rock always refuses a step; people and monsters only
  while the Object cards are shown (the game always tests them; since 2026-11-30 the 3D view's walk blocks neither). Not
  simulated: stamina, fights, chests and bags, the crystal, talk and the way back, messages and map names, the roaming
  monster, Stormhold's boss healing, the game's 250 ms pass and its busy flag (the app keeps one pending press, the
  last), and Dawnstar's stale sidestep flag after a way back. The walk starts at the snap of the 3D eye (since
  2026-11-30, `TravelsGameSnap`: among the cells that refuse no step under the Object cards' state, in the shown map and
  the maps beyond its passages, the one whose canonical eye for the eye's nearest facing is nearest the eye in the level
  plane; it says so when the eye's own cell refused), or where the scene starts when no cell of those maps lets a player
  stand; the 3D camera follows it, so the 2D map's focus does too. Chosen from the solo 2D map (since P5, design d20
  P0.3), the walk starts at the snap of the place the map carries into 3D, Shared's own capture (the view's center
  clamped into the entry's frame, once the view has moved off its home framing or an element is selected; with neither,
  the walk keeps its place), and nothing is recorded. Leaving Original Art on the entry it was last shown on, by any view
  (since 2026-12-01, `TravelsOriginalArtReturn`; "2D map" and "2D + 3D" too since P5; a cover dropped with its entry or
  source returns nothing): where the walk began and facing as it began, in the scene it began in (or with a walk
  that never began), the 3D camera exactly as it was; otherwise the camera stands in the walk's cell by the camera's
  start rule, in the walk's own map's entry, opened one dispatcher turn later and never when "2D map" was chosen (in
  the 2D + 3D split view again when it was shown); either way in the
  motion mode the 3D view had when Original Art was chosen (it used to switch to walk mode; with nothing recorded, the
  mode stays as it is). The host moves the keyboard focus into the Original Art view when it is chosen and into the 3D
  viewport when it is left. The game screen panel and the Game's frame, Fog and Game lens switches leave the Settings
  while Original Art shows; the panel shows the game position
  nearest the 3D eye by the same snap with the game's full refusal (rock, a person or a monster, whatever the Object
  cards show), so with the cards shown it shows the place Original Art would open at, and its export never refuses that
  place for what the cell holds. Shared's viewer shows the Original Art view over the 3D view, which keeps drawing under
  it; native captures and exports contain the scene, not the Original Art view (its picture is `classic screen export`).
  Its former name Faithful was none of the app's three other uses of "Faithful": the Faithful preset of the Performance
  card (the game on its best settings), the viewer's faithful texture filtering, and `render classic-world --faithful`
  (textures point sampled at full resolution). Nobody has looked at it: no window or capture of it has been run. Built
  and tested in the Mobile session's own build copy (a separate clone at `c2e917c98` with the Shared pin `0a7c7b7d`, the
  package and its thirty Resources.resw entries applied; build.ps1 -Full -AnalyzerProfile Development, both targets, 0
  errors). Its final text, one test corrected, was built only together with a later package stacked on it (the game's
  frame of the 3D picture, not committed; 0 errors) and tested so: of the classes it named 2,378 tests, 2,017 passed,
  360 opt-in skipped and 1 failed, a source pin on another file that `28c7da68e` corrected since; with `RUN_BUCKET_B=1`
  the Travels and classic capture classes 1,602, 1,601 passed, 0 failed, 1 skipped. The Full analyzer profile and the
  whole default suite were not run, and no other build of `f3efe96ab` is recorded. The snap of 2026-11-30
  (`TravelsGameSnap`: where the walk starts from the 3D eye, and the Game screen panel's place) is newer than that
  build: it was built and tested in Mobile build 063.
- Looked at: two windowless captures of `render classic-world` by the integrator (2026-11-15, at `4a4c1df3a`),
  Stormhold's camp (travels/dungeon/1) and Dawnstar's map 2 (travels/dungeon/2), each from its start pose. The
  integrator's words: "generated approximate geometry with source wall textures and derived flat ceiling/floor
  colors, NOT original-game pixel acceptance"; its captures of the same poses at `056ee2b80` are "pixel-identical to
  their 4a4 predecessors". The Mobile session read in the camp's capture the closing face at the end of the north
  passage. Nothing in them was compared with the game, which draws no 3D, and the view has not been run in the window
  (the integrator: "No visible GUI run"). The model takes the pictures, sheet columns and cells that the view
  comparison of section "Stormhold and Dawnstar: the game's screen" checked at its 41 positions (the town or camp and
  map 2, along the cells those views read); that the model's walls agree with the game there is Inferred, not
  compared. Those captures predate `15f240509`: the maps beyond the passages (which take the place of the closing
  faces there), the floor and ceiling tiles, the four-repeat walls and the fitted lens and start view. The integrator
  has run no build, window or capture of `15f240509` (its entry of November 16: "No new BMT build or app/capture
  validation yet"): nobody has seen the maps beyond the passages in 3D, the panel or the new look. The three
  packages' tests passed in the Mobile session's own build copy (a separate clone at `3d07e0be1` on an earlier Shared
  pin, the three packages applied, whose 47 paths the commit holds byte for byte by the Mobile session's comparison;
  Fast profile, November 16): 1,656 tests of the classes it named, 0 failed, 422 opt-in skipped, and with
  `RUN_BUCKET_B=1` 1,479, 0 failed, 1 skipped (a Shadowkey archive fixture). The Development and Full analyzer
  profiles were not run.

## Stormhold and Dawnstar: model export

`scene info <JAR|its folder> -e travels/dungeon/<n>` and `scene convert <JAR|its folder> (-e travels/dungeon/<n> |
--all) <dir> [--format glb|blend]` export the 3D view's model of a map unchanged (`513b9fd84`), through the shared scene
workflow. No file holds a map: the entry's bytes are its generated cells (`bmt.travels.cells/1`).

- ⚠ Entries are the world catalog's ids, travels/dungeon/1 (the hub) to travels/dungeon/37; `dungeon/<n>` is refused
  (exit 2) with the right name. Output: `<dir>/<JAR or folder stem>/travels/dungeon/<n>.glb`; an output named `out.glb`
  is a directory.
- ⚠ By the scene layer convention the default export's scene draws neither the derived floor (`scene.terrain`) nor
  the object cards (`scene.markers`, `384650045`), both default off, and does draw the derived ceiling
  (`scene.ceilings`, default on), though the 3D view draws all three: `--include terrain` adds the floor,
  `--include markers` the cards, `--layers scene.lights` (an empty set) draws the walls alone. The closing faces are
  in the walls mesh. The floor stays in the file as a node without a mesh, referenced by no scene. A `.blend` holds
  the floor object in the collection `mt_layer:scene.terrain`, hidden by default. A card in a GLB keeps its rest pose
  (facing +Z, south) with its billboard declaration in the extras, as Arena's flats do; the Blender package aims it
  with a constraint (Inferred: ArenaSceneFlats' remarks on the GLB writer and the Blender admission of a typed
  billboard). The integrator's all-layer GLBs of `8491d3575` hold Dawnstar's cards in its marker alternative (the run
  bullet below); a Blender package with cards was not run.
- ⚠ `--layers all` with a GLB: before `8491d3575` (the Shared pin with all-layer export) Shared's GLB writer could not
  give one root different children per layer scene, and each item ended Unsupported (exit 1). Since then the
  integrator ran it on both JARs, in its words: "Original Dawnstar map2 and Stormhold camp JAR all-layer GLBs now
  PASS: seven scenes each and Khronos 0 errors/0 warnings". `--layers all` with the Blender package was not run.
- The three diagnostics (four on a map with an object card set, `384650045`) print as `source warning` lines of
  `scene convert`; neither they nor the native row (seed,
  digests, cuts) are in the GLB. Shared replaces a scene's initial extras with its typed carriers (the contract the
  test corrected in `fe2d1a60e` pins), so the GLB's `extras` hold `multitoolSource` (`relativePath`
  `generated/travels-<game>-map-<nn>` and `sha256`, the grid's) and
  `multitoolFidelity` (source provenance `ReaderSupplied`; each derived image a row `image.produced-payload` with
  the outcome Degraded and its recipe), and the file holds the relabeled layer labels (the floor's, the ceiling's
  and, with cards, the markers'). The format id
  `bmt.travels.generated` and the document's identity are in the source document (`scene info` prints the format),
  not in the GLB.
- No fog in an export: `scene info` and `scene convert` open the install without a palette light environment, so the
  model holds the plain pictures only and no `travels.fog.*` layer set (`645c3f08c`). Dawnstar's walls draw its
  far wall picture (`afedc86d9`, section "Stormhold and Dawnstar: the 3D view").
- A map is read only through its install. An install whose view pictures do not read lists its maps and refuses each
  read, quoting the map's catalog detail.
- Run by the integrator on the real games (2026-11-15), before the cards: Stormhold's map 1 and Dawnstar's map 2,
  once `44f4917cd` had made the generated PNGs "declare the existing row-major contract"; its words: "Original
  Stormhold 1/Dawnstar 2 scene info and GLB export now pass. Both real GLBs pass installed Khronos 2.0.0-dev.3.10 with
  0 errors/0 warnings. Both real Blender exports and Dawnstar include-terrain pass; Blender 5.3 independently reopens
  all 3, confirming terrain hidden by default and visible when included." After the cards, at `8491d3575`, the
  all-layer GLBs of the same two maps (the `--layers all` bullet), in its words: "Dawnstar's marker alternative
  contains 15 monsters + 5 chests; its default excludes them. Stormhold camp has zero admitted cards." No exported
  model has been compared with a game: the model is this app's presentation of the generated cells.

## Stormhold and Dawnstar: table columns

- **Every column of monstersin.dat and the item fields carry names from what the games' code does with them**
  (`c0dcd9ce7`; both games' code read by a specification reader as a behavior oracle, clean room). The games' code
  gives no names (its classes and fields are obfuscated): the names are this port's. They live in one table,
  `TravelsColumnNames`; the records (`show` and the Records view) and the Actors tab's stats take them from there
  (`list` and `diff` show only FormID, signature, EditorID and name).
  No record is added or removed: 440 and 482, as before.
- monstersin.dat is a 4-byte count, the names, then 17 bytes a row in both games, with no 18th column (Read; 41 rows
  in Stormhold, 42 in Dawnstar, Measured). A monster's type is its row index plus 1, never column 0 (Read). A census
  of every reader in both games finds no reader of columns 0, 1, 12 and 13 after the load (Read). Three contests use
  the table, the monster's attack, the player's melee blow and a spell cast at the monster: each side's chance is
  kept within 10 to 95 percent and each side rolls 1 to 100; the player's skill rank over the monster's rank, cut
  at column 2 (a negative one is not limited), moves both chances 5 points per rank (Read). A contest gives 3 when
  the acting side succeeds and the other fails, 0 for the reverse, else 1 or 2 by the rolls (Read); this note calls 3
  a clean hit (an Inferred name). The records `SMON` and
  `DMON` carry one field per column, in file order:
  - 0 `Id`: the row number plus 1 on every row (Measured); not read by the game.
  - 1 `Family`: 1 for types 1 to 5 up to 8 for 36 to 40, then 9 for type 41 and 10 for Dawnstar's 42 (Measured); not
    read by the game. It is NOT the spawn rule the app called it before `c0dcd9ce7`: a dungeon takes its monster
    types from a per-level type table, and the picture bands 1-5, 6-10, 11-25, 26-40 do not follow it (Read).
  - 2 `SkillAdvantageCap`: the most ranks of the player's surplus that count in each contest (Read; Measured 7, 5,
    3, 3, 2 within each group of five).
  - 3 `AttackChance`: the monster's percentage in its attack contest, less 5 per rank of the player's armor-skill
    surplus (Read; Measured 40 to 60).
  - 4 `AttackRank`: the rank the player's armor skill (Heavy or Light Armor, by the body armor) is measured against
    when the monster attacks; with column 10 it decides whether the three kill items 97 to 99 kill the monster (both
    at most 13, 22 or 29) (Read).
  - 5 `Damage`: the monster's raw damage less the player's armor rating (doubled on result 1), at least 4;
    the player loses raw x maximum health / 100 (Read), so raw damage counts hundredths of maximum health
    (Inferred). Its scale is the item power scale, not hit points.
  - 6 `DefenseChance`: the monster's percentage against the player's melee blow, less 5 per rank of weapon-skill
    surplus (Read; Measured 0 to 50).
  - 7 `DefenseRank`: the rank the player's weapon skill is measured against in melee (Read; Measured 1 to 35, 90 for
    Stormhold's type 41).
  - 8 `Armor`: subtracted from the player's melee damage (doubled on result 1) and from the damage of spells
    9, 11 and 20 (Read); the item power scale.
  - 9 `MagicResistChance`: the monster's percentage against a spell cast at it, less 5 per rank of spell-school
    surplus (Read; Stormhold's magicka-cost branch Inferred the same as Dawnstar's). What a failed spell does beyond
    its magicka cost and multiplier was not read, so the app never calls it a resistance that cancels a spell.
  - 10 `MagicRank`: the rank the spell school is measured against; it also sets the strength of spells 16, 19 and 20
    and, with column 4, the kill items' gate (Read).
  - 11 `Affliction`: on a clean hit, 30 times in 100, the player gets ailment n (0 none) (Read; values 0 to 8
    Measured); value 2 also summons three monsters near the player (Read). The record adds `AfflictionName` right
    after it for 1 to 8, the name the game's status screen shows (Read): Dawnstar Frost Limbs, Snow Mirage, Blind, Troll
    Thirst,
    Glacier Curse, Grievous Harm, Terrified, Winter Worn; Stormhold Stone Blood, Delusions, Blind, Vampirism, Mana
    Burn, Grievous Harm, Terrified, Haunted.
  - 12 `Column12` and 13 `Column13`: not read by the game; what they were meant for is Open (Measured: column 12 is
    20, 20, 25, 25, 40 or 50 by place in a group of five, column 13 0 to 38).
  - 14 `HitPoints`: copied into the monster when it is made; every blow the player deals is first scaled by this value
    / 100 (Read). Stormhold restores it on every type-41 monster of map 37 when the player steps out of map 37
    (Read).
  - 15 `DropChance`: the percent chance of loot: a roll of 1 to 100 at most this value, or always when the caller
    forces the drop (Read).
  - 16 `LootRolls`: how many 1 to 100 rolls the loot step makes (at least one); the highest picks the loot column
    (Read).
- Signedness, corrected: Dawnstar's column accessor masks a byte to 0 to 255, but its attack, loot and construction
  code reads columns 2 to 5, 11, 14, 15 and 16 signed (Read); Stormhold's accessor and the same reads were located
  but not checked for the sign (Inferred the same). No shipped value reaches 128 (Measured: the largest are 125
  in column 14 and 90 in Stormhold's column 7), so the reader keeps the bytes as stored and the values agree.
- itemsin.dat column C, `power`, is read SIGNED by both games' accessor (Read); the reader keeps the stored byte
  (TravelsTableTests pin it unsigned). The record names it by the item's type NUMBER (1-based, Measured), the same in
  both games: types 1 to 4 `WeaponValue` (the equipped weapon's raw damage in every melee blow) and 5 to 10
  `ArmorValue` (weighted into the armor rating: body 4, boots 2, gloves 2, helmet 1, shield 1, the sum divided by
  10), both shown signed; type 11 `GiftAppreciation`, four 2-bit levels from the highest bits down, shown as
  "Alhavara: 2, Beatrice: 1, Chung: 0, Delacroix: 3" in Dawnstar (its champions 5 to 8) and "person 0: 2, person 1:
  1, person 2: 0, person 3: 3" in Stormhold, whose persons 0 to 3 are not joined to the camp people's names (who they
  are was not read); level 0 refuses the gift, 1 to 3 add to that person's favor (Read). Stormhold's type 15 (Hollow
  Crystal) keeps `Power`: given to a person, it is subtracted from a counter of that person, floored at 0 (Read);
  what the counter means is Open. Every other type keeps `Power`, and no code reads it (Read). Corrected: the app's
  earlier "the signed reading is wrong", the crystal effect id, the lock-pick strength and the hollow crystal's
  capacity (none of the last three has a reader).
- itemsin.dat columns D and E: in Dawnstar `BuyPrice` (a merchant refuses a sale above the player's gold, else takes
  that much and lists it beside the name) and `SellPrice` (the gold paid for an item sold, shown in the sell list and
  its confirmation) (Read); in Stormhold they keep `Value` and `Value35`, and no code reads them (Read: a census).
  Corrected: the app said only a debug listing reads them. E is floor(D x 7 / 20) on all 109 Stormhold rows and 100
  of Dawnstar's 101 (Measured; Troll War Axe 2209 gives 683). A name proved in one game is not carried to the other.
- charin.dat class-row columns 11 and 12 keep `Field11` and `Field12`: applying a class copies them into the
  character and the save stores them; nothing else reads them (Read, a census in both games). What they were meant
  for is Open (Measured: 0, 4, 2, 12, 8, 4, 8 and 7, 10, 5, 6, 5, 3, 1 for classes 0 to 6, the same in both games).
- What a user sees: `show <JAR> MONSTER_<name>` prints the 17 fields (and `AfflictionName`) where it printed a packed
  `Stats` string, which is gone; `list` and `stats` are unchanged. The Actors tab lists a monster's 17 columns in file
  order, the four not read marked "(not read by the game)" and the ailment as "4 (Troll Thirst)"; Oblivion mobile's
  keys 12 and 16 carry the same mark. Nobody has looked at it in the app window.
- Open: `droppeditemsin.dat` is unchanged: its cells are read unsigned where a specification reads them widened with
  their sign, and its columns 1 and 2 keep the names `ScrollItem` and `ScrollSpell`, which a specification questions
  (an item and its amount); what each ailment does after its bit is set, and the two timers ailments 4 and 5 set;
  Stormhold's per-person counter; where the per-instance bonus byte the item description adds to a weapon or armor
  value is set;
  Stormhold's armor- and weapon-skill rank methods beyond their item-type reads (Inferred the same as Dawnstar's).
- Tests: TravelsColumnNamesTests, TravelsRecordSourceTests and TravelsActorListBuilderTests (default suite); the
  census and the kept keys stay pinned by TravelsRecordSourceRetailTests (opt-in). They pass in the Mobile session's
  own build copy at the tree's head (both targets, Development analyzer profile, 0 errors and no analyzer diagnostic
  on the package's files; the focused classes without game files: 2,442 run, 1,993 passed, 448 opt-in
  skipped, 1 failed (the one failure is
  NativeOffscreenCaptureSourceContractTests.ClassicCapture_ReceiptAndPaneDrawPaletteLightsThroughOneRegistry, which
  reads only the source text of the capture's files and pins a literal that the capture receipt's commit replaced; this
  package touches neither file); with RUN_BUCKET_B=1 on the real builds: 1,775 run, 1,774
  passed, 1 skipped (an archive fixture of another game), 0 failed); the Full analyzer profile and the
  whole default suite were not run. Measured there: no retail weapon or armor item stores a power byte above 127
  (Measured by the opt-in TravelsRecordSourceRetailTests.TheLargestWeaponAndArmorPowerByteIsMeasured on both builds: 51
  such items each, the largest stored byte 51), so no weapon or armor value shows negative.

## Stormhold and Dawnstar saved games

Stormhold and Dawnstar write each save as one MIDP record store with 111 big-endian records.
Record 1 contains the character, inventory, spells and location. Records 2 through
37 contain the monster tables for maps 2 through 37, records 38 through 73
contain the chest tables, records 74 through 110 contain the dropped-item lists
for maps 1 through 37. Record 111 holds the Stormhold camp or Dawnstar town state.
The character name
uses Java's length-prefixed modified UTF-8. Its encoded length determines the
offsets of the fields that follow. The dungeon layouts are generated again on
load. The save stores the objects and their state.

`save decode <store>` prints the decoded fields. `save report <store> -o <folder>`
writes the same fields as text and CSV. FreeJ2ME-Plus stores the JSON index
(`<base>.rms`) and a file for each record (`<base>.<id>`) under
`save/rms/<suite>/`. Pass the index, one of its record files with the other files
alongside it, or the suite folder. The commands also accept a folder whose files
are named `1` through `111`. Use `--game <JAR or folder>` to name the install whose
tables supply readable item, monster and location names. When the reader finds
the JAR alongside the emulator's save tree, it uses those tables automatically.
Without the game tables, it shows the stored IDs.

In Explore, open the game's JAR or install folder and go to **Data > Records >
Game Data > Saved games**. The browser looks under `save/rms/<suite>/` next to the
JAR or inside the install folder. FreeJ2ME-Plus names the suite after the first
entry in `MIDlet-1` from the manifest.

Choose **Open file or archive** in Explore to open a played save directly.
Select the `.rms` index or one of its numbered record files and keep the
companions together. The saved game appears in the same Records group.

The reader requires all 111 records for a complete save. Dawnstar writes a
38-byte last record with the serial counters, nine greeting flags, four
champions' state and a pending death response. Its character record adds clue
flags and a packed traitor byte. The reader displays the byte and applies the
same bit extraction as the game's loader. Stormhold writes a 57-byte last record
with its camp people and Warden state. Dawnstar's first-run marker is excluded
from the save listing.

The supplied FreeJ2ME-Plus 1.52 builds write a millisecond timestamp but reopen
the store with zero. Both games then delete the new store during cleanup.
Isolated copies that restore the 64-bit timestamp passed Continue Game and
retained a replacement save in both titles on Windows and in the windowless
runner. The saved samples from the unmodified emulator were copied before
cleanup.

## Oblivion mobile saved games

Oblivion mobile keeps one save slot: record 1 of the MIDP record store `ESO`, big-endian. The game adds record 1 to
an empty store, overwrites it after that, and never reads another record. All five builds (2006-7-14, 2006-9-8 and the
China builds of 2007-9-10, 2007-9-20 and 2007-12-4) write the same layout. The layout comes from a written reading of
the save and load paths of every build; a header-only record that FreeJ2ME-Plus 1.52 wrote for the 2006-7-14 JAR
(`37 39 33 00 00`) matches it byte for byte. No in-game record has been captured yet.

| Offset | Bytes | Field |
| --- | --- | --- |
| 0 | 3 | Key bindings for Quick Health, Quick Magicka and Toggle Attack, signed (defaults 55, 57, 51: the keys 7, 9, 3) |
| 3 | 1 | Sound. English builds: 1 is on (they offer no sound setting and write 0). China builds: 0 is on |
| 4 | 1 | 1 when a game follows. Any other value ends the record |
| 5 | 1 + n | The script that was current, as a signed length byte and n bytes (for example `/l03_3.scr`) |
| A = 6 + n | 1 | Actor slot plus one (1 for the player) |
| A + 1 | 1 | Class row 1 to 8. The stats screen names row r with text id 8 + r (Monk to Battlemage) |
| A + 2 | 3 | Experience, unsigned 24-bit |
| A + 5 | 2 | Level. The loader keeps only the low byte, signed |
| A + 7 | 12 | Strength, Intelligence, Agility, movement speed, Endurance, Willpower: signed 16-bit each |
| A + 19 | 2 | Equipped weapon row (0 is none). The loader keeps only the low byte, signed |
| A + 21 | 4 | Detection range and attack range, signed 16-bit |
| A + 25 | 1 | Team |
| A + 26 | 2 | Gold, unsigned 16-bit |
| A + 28 | 1 + m | The sprite set (`/oh_pc.cml`), as a signed length byte and m bytes |
| A + 29 + m | 1 + 2k | Item count k, then per item a byte (bit 7 equipped, bits 0 to 6 the category: 0 weapon, 1 armor, 2 potion) and the row |

A record is 5 bytes without a game, else 36 + n + m + 2k. The stats screen shows the five attributes at three times
the stored value; movement speed is not its Speed. Weapon row r is named by key 1 of the row's weapon block in
`startup.scr` (text id 180 + r in English), armor by its armor block (107 + r), potions by their potion block (148 + r).

Not stored: the name (the loader sets "Champion", or U+52C7 U+8005 in the China builds), Personality (0 after a
load), health and magicka (refilled), the position, the quick potions and the spells. A load replays the saved script
from its first label. Three things write the record: Save Game in the shop and save menu (scripts from l02_2_1 on, not
l01_1), Save Changes in Custom Controls (anywhere, from the main or the pause menu) and, in the China builds, the
sound setting.

The reader fails where the game fails: no record 1, a record cut short, or a length byte of 128 or more (negative as
the game reads it). An item count of 128 or more is negative too, but then the game loads an empty inventory; the
reader keeps the stored entries and says none load. Bytes after the last field and records other than 1 are
reported. Path bytes outside printable ASCII show as `\xNN`: every path the game writes is ASCII.

`save decode` and `save report` take the store's `.rms` index, one of its record files, the suite folder or a
numbered folder named `ESO`; Explore lists the store under **Saved games** as for Stormhold. FreeJ2ME-Plus keeps it
under `save/rms/Elder Scrolls/` for the English builds, `save/rms/上古卷轴IV湮灭/` for China 2007-9-10 and 2007-9-20
and `save/rms/SGJZIVYM/` for China 2007-12-4. With the install (`--game`, or a JAR beside the save tree) the class and
item names are the game's own and the build comes from its text tables; without it the build comes from the suite
name, and an unknown suite shows both readings of the sound byte.

## Oblivion mobile: classic map info and classic map export

- **`classic map export <JAR|folder> --world-entry oblivion-mobile/level/STEM -o <dir>`** (`8ceb7e939`) writes what the
  2D view draws, one pixel a screen pixel, as new files named after the id (`oblivion-mobile_level_STEM_*.png`):
  `_floor.png` (every tile layer but the last, one whole layer after another), `_overlay.png` (the last, the live
  object layer), `_walls.png` (the passability diamonds, diagnostic colors) and `_composed.png` (floor, then overlay
  over it, each at its own screen
  origin as Explore > Maps places them; transparent where neither draws). Each printed line gives the picture's screen
  origin. A level without an atlas (l01_r of 2006-7-14 and China 2007-9-20) writes `_walls.png` only and says why; a
  1 x 1 room (l06_a, l06_b; l01_r of China 2007-9-10) has no floor and says so. An existing output refuses the export
  before any picture is written. `--scale`, `--storey`, any `--colors` but textures and the Arena options are refused;
  an install without `--world-entry` is refused with the route to take.
- **`classic map info <JAR|folder>`** lists the levels in catalog order (size, tile layers, the atlas the scripts pair,
  placed tiles, tile art yes or no; yes means the paired atlas reads); `-e STEM`, `-e STEM.jtm` or
  `-e oblivion-mobile/level/STEM` prints the detail Explore > Maps shows. A loose `.jtm` is not routed.
  The command forwards its cancellation token (OblivionMobileMapInfoCancellationTests; the foundation's
  correction in the same commit).
- Measured (2026-11-12, an independent Python mirror): no sheet pixel of the three builds has partial alpha, so the
  composed picture's blend never mixes; the JAR and the Unpacked folder hold byte-identical read files on all three
  builds. Bucket B: OblivionMobileMapCommandRetailTests.
- **The background is drawn one whole layer after another** (`92dccb534`; Read 2026-11-13 in the three javap listings):
  the game pre-renders every tile layer but the last into an off-screen image filled first with one color, the
  layer loop OUTERMOST and inside it the cells first coordinate outer, second inner, both ascending over the visible
  window (English `b.b(Graphics)` offsets 57 to 334, China 2007-9-20 `e.l()` and 2007-9-10 `d.k()` offsets 56 to
  332); `paint` draws that image and then the last layer cell by cell with the actors. BMT looped the layers inside
  each cell until then, so a later cell's low wall covered an earlier cell's roof, torch or floor diamond on a
  higher layer (sawtooth roof edges, notched wall feet, buried torches). The floor and composed pictures of a level
  with two or more background layers (13, 13 and 14 levels) can change; measured for ten 2007-9-10 levels (396 to
  88,497 pixels). Their sizes, origins, alpha and opaque counts cannot change. The fill color is not drawn (next
  bullet).
  Bucket B: OblivionMobileDrawOrderRetailTests.
- **What the game shows where no tile draws, and what a level picture leaves out** (no code change; Read 2026-11-13 in
  the English and China 2007-9-10 listings by a reader and an adversarial second reader, in the China 2007-9-20
  listing by the first reader only; the counts are Measured by point probes and a census over the staged builds).
  Before any tile, the game fills its off-screen image with ONE color: a static field of the level class (English
  `b.c`, 2007-9-20 `e.c`, 2007-9-10 `d.c`), 0 from the class initializer and written only by script opcode 64
  (SETCOLOR, a 24-bit value). No map load resets it, so a level whose scripts set no color shows the color the
  script before it left. The English scripts set it 18 times: 0, 0x3685B7 (l01_1 right after its LOADMAP; l04_4),
  0xF0F0F0 (l03_3 after its LOADMAP; l06_6, l06_6a, l06_6b), 0x8ACEF2 (l06_6a, l06_6b) and 0x103C50 (l08_8); the
  2007-9-10 scripts hold the same 18 uses; no script of l11, l12, l13, l14 or end sets one. BMT leaves those pixels
  transparent: a hole in a level (cells without a tile, l09_1 and l12_1), the hairline seams between some edge
  tiles (l10_1, l02_1: 15 to 29 pixels where both tiles' art is transparent) and the space around a level are
  alpha 0 in an export and one solid color in the game. Which color a level shows needs the label flow of its
  scripts (Open). At a stored cell the two draw the same: only id 0 is skipped, the first definition of an id wins,
  a level tile always draws its first frame, a cut frame lands at the cell point plus its offsets, clipped to its own
  box and mirrored in place, and nothing is clipped to the map. Measured for the three builds: no stored cell holds
  an id its atlas lacks (the game would fault there, BMT would leave a hole), and no level sprite has several frames
  or a mirrored frame. ⚠ A whole-image entry (an image block without sprites) is drawn by the game as the whole PNG
  at the PNG's own size, unclipped and unmirrored; BMT cuts the block's own rectangle and draws nothing when the
  block has no size. Equal for /c9.png (id 210: the block is the whole 16 x 37 PNG); different for the 2007-9-10
  /b.png (id 99, 62 x 17, a block without a size), which no stored cell and no SETTILE places. A picture of the
  stored map leaves out what the game adds while it runs: cells that scripts write (SETTILE: 121 uses in the
  English scripts, 120 in 2007-9-10, on any tile layer; pickups), the actors, the interface frame (level tile 200 at
  the screen's corner) and the effects of /oh_magic.cml.

## Oblivion mobile: the China builds

- **China 2007-9-20 and 2007-9-10 read** (`a3b6e358e`; javap listings Read, corpus Measured 2026-11-11). The third
  install marker is the text table each build's loader opens: lang_0.txt (2006-7-14), lang_0.dat (2007-9-20) or
  lang.dat (2007-9-10). Records: 1,261, 1,261, 1,307 (maps 17/17/18, atlases 21/21/31, scripts 32, text
  546/546/574, actor templates 20/20/23 since `f6c85d836`, definition blocks 550/550/551 since `893bb1412`,
  conversations 75/75/78 since `041ab6557`);
  2007-9-20 is the 2006 data set (32 scripts, 17 maps byte-identical) with Chinese tables and re-cut sheets. A .dat
  table: big-endian u16 count, then per record s16 id, u16 byte length, Java modified UTF-8 (not Encoding.UTF8).
  ⚠ lang_N.dat is looked up by STORED id, base table then overlay, as lang_N.txt; lang.dat by record POSITION,
  1-based: its stored ids 0..573 are never read and its engine discards LOADLANG's operands (one table, no overlay).
  2007-9-20: lang_8 id 366 and lang_10 id 365 differ from lang_0 and are never shown (the base table answers first).
  Every case 0 to 78 reads the same operands in the three interpreters (Read), so the opcode table's widths hold
  for all three (14 reads its second byte only when the first is 0 to 4; the decoder always reads two); tiling
  only confirms them. Opcode 79 exists only in the 2007-9-10 interpreter: a slot byte, then a value byte the
  engine reads only when the slot holds an actor (as 78). At its one use (end_16.scr byte 627) 0, 1 or 2 operand
  bytes tile; only 2 decodes no error opcode. Opcodes 5 and 65 are used once each there; 6 only as the
  label byte of l04_4b.scr's orphaned marker. Opcodes 5 and 6 read one byte and do nothing with it (Read, all three
  builds). The table is the union of the builds' interpreters. ⚠ A repeated atlas id keeps its FIRST definition
  (every build's loader appends, its lookup returns the first match); four 2007-9-10 atlases repeat one (l03_l3 63,
  l11_l11 111, l13_clrl 89, l14_l14 22). An atlas pair (two big-endian u24s) is a palette substitution that only the
  2007-9-10 loader makes, on the sheet's first PLTE before it creates the image: every entry equal to a pair's find
  takes its replace, compared with the entry's stored color (pairs never chain) and the last matching pair wins; tRNS is
  untouched, so alpha stays with the index; the engine leaves the PLTE CRC stale (BMT rewrites it: its decoder checks
  it). ⚠ The image belongs to the ENTRY: the engine caches a paired listing under path + ".p" + CRC-32 of its pairs, and
  l03_l3.cml lists common_walls.png twice, once with pairs (l03_1's 175 tiles 125 to 127 stay in stored colors). The
  pair index runs per atlas, not per entry: the game cannot load an atlas with two paired entries (none exists; BMT
  would draw both). BMT applies the pairs per entry wherever it draws tiles (`82b4f73d7`), the 24 on the three level
  atlases: l01_1, l03_1, l04_1, l06_1 and l14_1 draw 997 recolored common_walls.png tiles (their details count them as
  palette-paired tiles). The 42 on 11 actor atlases recolor 10 actors in the game, as the atlas sprite view below draws
  them (oh_emperor's one pair matches no palette entry). 65 (LEVELUP) raises the actor in a slot to a level, adding 1
  to its seven attributes per level; 79 (SETWINGS) draws /wings.png on the actor when its value is 1. Bucket B:
  OblivionMobileChinaRecordSourceRetailTests, OblivionMobileChinaScriptRetailTests, OblivionMobileChinaWorldRetailTests,
  OblivionMobileChinaRecolorRetailTests. What the China builds change in a dialog line or a prompt (the 2007-9-10
  Akatosh name, the replaced MSG texts) is in "Oblivion mobile: conversations".

## Oblivion mobile: script opcode names

- **Each opcode name says what the interpreter case does** (`82b4f73d7`; every case Read in the English and 2007-9-10
  listings (79 only in 2007-9-10) and in the 2007-9-20 listing by case body or call list, and checked by independent
  readers, 2026-11-12; the names are BMT's, the game carries none; no width changed). Script records and decoder
  messages written before then used names that misstate the case: SOUND (68) and SOUNDT (69) are EFFECT and EFFECTLOOP,
  an /oh_magic.cml animation at x, y that 69 replays every N seconds until EFFECTCLR (70); the English build references
  no audio API and no build plays a sound there. LOADIMG (72) is FREEIMG: it loads nothing, it drops every cached image
  whose name starts with the string, and the 2007-9-10 interpreter reads the string and does nothing; an OMSC record's
  Images field lists those strings. DIALOG (15) is SPAWN: it creates the actor in a slot from an actor template at x, y,
  the text being its display name; no dialog opens. SPRPOS (17) is MOVETO, a walk target (TELEPORT, 36, places at once).
  SHOP (47) is GENLEVEL, a random level from a level generator row (the shop is SHOPSAVEMENU, 45). TILE (16), TILECLR
  (27), TILERECT (50) and TILERECTCLR (51) are TRIGCELL, TRIGCELLCLR, TRIGRECT and TRIGRECTCLR: they set or clear a
  cell's three script-trigger labels (enter, leave, action key; enter and leave Inferred from the run loop) and never a
  tile (SETTILE, 18, does). Five more names were vague or wrong: SETMODE (10) is SPLASH, a frame of the interface sprite
  set over a color fill; SPRCMD (34) is SETATTR, which writes one field of a live actor; SPRX (41) and SPRY (42) are
  MOVEX and MOVEY, walk targets on one axis; RESETACTOR (67) is RESETTMPL, which restores an actor template and changes
  no live actor. ⚠ 48 stays OP48: two builds clear the map layers, 2007-9-10 restores a saved map.

## Oblivion mobile: script listings

- **Every OMSC record carries a `Listing` field: the script as a listing in BMT's own notation** (`fa81e7082`; the
  interpreter cases Read in the three builds' javap listings as a behavior oracle, 2026-11-16; counts Measured). The
  game ships byte code only and carries no names: the mnemonics and operand names are BMT's, and the listing's header
  says so. `show <JAR|its folder> <FormID> --full` prints it after the panel as a verbatim block; without `--full`
  it stays in the panel; the app shows it as one more generic field of the record (nobody has looked at it there).
  Use the FormID: `l01_1`, `l06_a` and `l06_b` also name an OMAP and an OATL, and `show` takes the first EditorID
  match. The text: five header lines (what it is, the build, the tables a lang id resolves through, the counts), one
  line per definition block, then each label in ascending offset, `label N at OFFSET, LENGTH bytes;` with what names
  it (the loader for label 1; CALL; BINDKEY; the enter, leave and action labels of TRIGCELL and TRIGRECT; ONDEATH;
  GENLEVEL; "not named by any operand of this script"; "no RET at its end"), then one line per instruction: the
  absolute decimal offset right-aligned in 7 columns, the mnemonic in 13, the operands as `name=value` joined by
  ", ", then `; ` and its notes. A definition block line gives its offset, kind and display name, then the fields the
  block records show (section "Oblivion mobile: definition blocks", since `893bb1412`), joined by "; "
  (`block at 4: kind 0 (Actor Template): Slot=3; Level=5; Speed=300 (world units per second)`); after the last block,
  a line for the script's one pickup list and one for any definition bytes the game never reads. Several values
  hold "; " themselves, so a block line cannot be split back into fields; the block records keep them apart.
  Instructions after a label's first RET are marked unreachable (only l04_4b.scr label 6 has them: 5 dead bytes,
  Measured in 2006-7-14 and 2007-9-10; they decode as 4 instructions, Inferred from the reader's widths and pinned by
  the Bucket B listing test). The reader's decode is the only decode: no width is decided by the listing, and there is
  no hex column (the reader keeps no bytes). A script above 1,048,576 bytes is not listed (the header and one line;
  the largest English retail script is 3,174 bytes).
- **Every SAY and SAYAT line ends with its speaker note** (`7f5a8f7c2`; the rules are those of "Oblivion mobile:
  conversations"). After its other notes, every SAY and SAYAT before its label's first RET carries
  `; speaker: CORE`, or `; speaker by start: start label L: CORE; ...` when the starts that reach it see different
  speakers (`start label L, reach K: CORE` when one start reaches it twice with different speakers; at most 4
  entries, then `; and N more`). CORE: a SAY's name before the first colon of its text, `(the text before its first
  colon)`, or `none (SAY, and the text has no colon)`; a SAYAT's slot name and the SPAWN that placed it (`, as placed
  at level start` for a slot an event start takes from the level start), `NAME (the player)`, the colon rule for an
  unnamed actor, `NAME (placed by start label N; depends on play)` for a slot empty at level start that another start
  fills, `none known: ...` for a slot nothing fills, `not known: ...` after GENLEVEL, `none: the game faults: ...`
  past slot 24, and `not known: no start of this script reaches this line`. Inside the parentheses, what depends on
  play: another start that changes the slot, the level start's own change after its first STATE0, the level start's
  stop, another start's SPAWN of the same slot, and in 2007-9-10 the Akatosh name. Three English lines:
  `    471  SAYAT        slot=1, icon=2 (sprite 204 over backdrop 202 of the actor's atlas), text=lang 235 "Oh, you're
  back! Did you find anything?"  ; speaker: Martin (SPAWN at 439)`
  (l07_7_cr.scr);
  `   1252  SAYAT        slot=16, icon=0 (none), text=lang 217 "The Dragon Throne is empty, ... Lord Dagon!"  ; speaker:
  Mankar Camoran (SPAWN at 1009, as placed at level start)`
  (l05_5.scr, its text shortened here); `    896  SAYAT        slot=1, icon=1 (sprite 203 over backdrop 202 of the
  actor's atlas), text=lang 77 "Quick! You must help me close this gate!"  ; speaker: Martin (placed by start label 10;
  depends on play)`
  (l02_2.scr). No other line changes.
- **`export scripts <JAR|its folder> -o <dir>` writes the listings as files** (`00700f23e`): one `<EditorID>.txt` per
  OMSC record (`--ext` changes the extension), its content the record's `Listing` field unchanged, UTF-8 without a
  BOM, lines ending in LF. No manifest: each listing's header names the script, the build and the text tables.
  `--id` (an exact EditorID in any case, or a FormID) and `-f` (an EditorID substring) select as for plugins, with the
  same errors. Refused, and nothing written: `--build-label` and a `--decompiled` other than `missing` (before the
  install is read); a target that exists without `--overwrite`, or that is a folder; two records whose file names are
  equal ignoring case; an EditorID that cannot name a file (empty, a character other than a letter, a digit, `_` or
  `-`, or a Windows device name such as CON). A folder is taken only when it carries all three install markers
  (`eso.ver`, `startup.scr` and a text table); one of those marker files (eso.ver, startup.scr, lang_0.txt,
  lang_0.dat or lang.dat) exports its whole install, while any other file of the folder (a `.scr`, a `.png`) is
  refused as an unrecognized format. Every other classic install keeps the refusal it had. Tests:
  OblivionMobileScriptExportTests.
- Glosses (Read in the English cases; in the China builds, cases 14, 24, 46 and 53 were read in both builds, 68 and
  69 in 2007-9-20, and 68 and 69 of 2007-9-10 with the English cases; they do the same except that 2007-9-10 alone
  maps effect kind 3 to effect 15, so the three builds print the same words except where a per-build note below says
  otherwise): MSG's third operand is the color (0 to 5 black, white, red, blue, yellow,
  green; any other value black), its fourth the position (0 centered, 1 centered and blinking, 2 and 3 scroll in
  from the left and from the right, any other value the left edge; always the bottom line). SETATTR names its key as
  the OMAC records do (`Speed (key 7)=200`): keys 11 and 12 are read and ignored, 16, 17 and keys outside 2 to 20
  take no argument, key 10 sets the wielded weapon number only and gives no item, a key 14 or 15 of 0 becomes 300 or
  200. HEADICON and SAYAT's icon: 0 none, 1 to 3 sprite 203 to 205 over the backdrop 202 of the actor's atlas, 4 the
  backdrop only, above 4 no change (what 202 to 205 picture is Open). SPRANIM's animation: 0 no walk and no target,
  1 walking, 2 and 3 the two legs of an escort walk, 4 attacking, 6 dead, 7 the player's bow shot, 5 unglossed, 8 and
  up past the 8-entry table; the words for 1 to 4, 6 and 7 rest on who sets each value in the English build, which
  was not re-read in the China builds (the table and the helper were). BINDKEY and UNBINDKEY's key 0 to 4 print as
  the MIDP game actions UP, DOWN, LEFT, RIGHT and FIRE (the platform's names; that these keys are meant is Inferred
  from the MIDP contract). EFFECT and EFFECTLOOP's kind 0, 1 and 2 are effects 8, 9 and 10 (`/oh_magic.cml` sprite of
  that id); any other kind is itself, except 3, which is effect 15 ONLY in 2007-9-10. EFFECTLOOP's seconds: 1 to 32
  "replays every N s until EFFECTCLR", 0 "plays once", 33 and up unglossed (that they also play once is Inferred from
  the 16-bit store of seconds x 1000). WALKTO's mode 0 and 1 walk y first, others x first; SETBLOCK 1 solid, 0 open.
- The build is the family of text tables the record source read (lang_N.txt 2006-7-14, lang_N.dat 2007-9-20,
  lang.dat 2007-9-10; none: "not recognized", no build notes, kind 3 unglossed). Per-build notes, from the opcode
  table's row comments (Read): SPLASH frame 4 (2006-7-14 opens the copyright page instead), frames 1 to 4 (the China
  builds change no state); OP48 (two builds clear the map's graphic layers, 2007-9-10 restores a saved map); LOADLANG
  (2007-9-10 reads both operands and drops them, so its table prints with no gloss); FREEIMG (2007-9-10 does nothing);
  opcode 79 outside 2007-9-10 (no case there: listed as 2007-9-10 reads it). COMBATAI and SETWINGS carry the
  empty-slot reading: the second byte is read only when the slot holds an actor (Read); with an empty slot a flag of 0
  or 1 runs as an opcode that reads nothing, so the stream stays in step (Inferred from the reads of opcodes 0 and 1).
- Text: a lang reference prints `lang N "text"` through the lookup the record's `Lang{id}` fields use (the base
  table first, then the overlay in force for the whole script; by record position in lang.dat), so a lang operand
  never shows a text its field does not; an id no table carries prints "(no text in force; the game shows an empty
  string)". Template sprite sets (the OMAC rule) and item names go through startup.scr and its own text, as the OMAC
  records resolve them. Every printed string is escaped onto one line: a quote and a backslash take a backslash, a
  character below 0x20 and 0x7F prints as a backslash, x and two hex digits, a lone surrogate as a backslash, u and
  four hex digits; a resolved text is cut at 2,000 characters with " ... (N more characters; see OMTX)". ⚠ The China
  builds replace some MSG texts at draw time (Read in 2007-9-20: eight English literals such as "Pull Lever" and
  "Key Acquired" become Chinese strings; 2007-9-10 has at least the "Pull Lever" one, its full list not read): the
  listing prints the STORED text, not what a China player sees.
- Limits. L1: a static listing: the runtime-conditional reads (BINDKEY's second byte, read only for a key of 0 to 4;
  the second byte of COMBATAI and SETWINGS; LOADMAP's second string after a failed first load) are listed as the
  decoder reads them, with a note where the listing can say one; the speaker of a line an event start reaches comes
  from the level start's end state or from another start, and its note says which. L2: one overlay for the whole
  script, the record's
  rule, not one per instruction; Measured, in file order: in no build does a lang reference stand in label 1 before
  that label's first LOADLANG (a walk through label 1's CALLs was not counted). The world layers' overlay rule
  (Explore > Maps) was not compared with the record's. L3: a value's meaning prints only where a reading gives it.
  L4: since `893bb1412` definition block keys print under the audited labels in PascalCase and the kinds under the
  audit's names (before, by number under BMT's kind names). L5: no hex column. GENLEVEL's labels print without the
  trigger rules (0, 254,
  255, above 127), which are Read for TRIGCELL and TRIGRECT only; PLACELOOT's pickup is glossed by the level-start
  rule (this script's kind-6 row: gold, else armor, weapon, potion), with item names through startup.scr's text.
- Measured (the main session's independent decoder of the same bytes, 2026-11-16): COMBATAI and SETWINGS 12, 12 and
  13 instructions, every second byte 0 or 1; EFFECTLOOP 25, 25 and 33, seconds only 1 and 2; effect kinds 0 and 1 in
  2006-7-14 and 2007-9-20, 0 to 3 in 2007-9-10 (6 of kind 3). Not compared: no listing was checked against a running
  game. Bucket B: OblivionMobileScriptListingRetailTests (one instruction line per instruction in every script of the
  three builds, those counts, the worked examples of startup.scr and end_16.scr).

## Oblivion mobile: conversations

- **Each start of a script is walked in play order, and every dialog line gets its speaker** (`7f5a8f7c2`; the engine's
  rules Read in the three builds' interpreters as a behavior oracle; counts Measured by the main session's
  independent decoder of the same bytes, 2026-11-17). `OblivionMobileConversations.Read` reads a script without
  running anything: its starts, each start's walk with its text entries (dialog lines, prompts and pages in one
  list, each in its channel) and the speaker of each dialog line, how each start is armed and whether it can repeat,
  where each walk ends, the dialog lines no start reaches, and the defects. Today it feeds the listing's speaker
  notes ("script listings") and, since `041ab6557`, one OMCV record per conversation (the bullet "One OMCV record per
  conversation" below). Product text and doc comments cite this section.
- Starts (R1, Read; the fixed point is BMT's). Label 1, which the loader CALLs. Every label named on an instruction
  that some start's walk executes: the enter and leave labels of TRIGCELL and TRIGRECT, 1 to 127 (0 and 255 none, 254
  no label; 128 to 253 are a script defect: the game faults when the player enters or leaves those cells); their
  action label, 1 to 127 (128 to 254 never run); ONDEATH's death label, 1 to 127 (the engine tests the signed byte
  for 0 or more; a 0 is a defect: the engine CALLs label 0, which no script holds, Inferred); GENLEVEL's action and
  enter labels, 1 to 127 (Inferred: their ranges were not read; another non-zero value is a defect that says so); the
  label BINDKEY binds to a key 0 to 4. A label reached only by CALL, or named only by an instruction no walk executes,
  starts nothing (the listing's label line still names it). An arming its own walk undoes starts nothing and is a
  defect: every cell of its span written again later on that walk with another label for its kind, or, for a death
  label, a later SPAWN of its slot (a new actor has no death label, Read). An ONDEATH on slot 25 or more is a defect
  and arms nothing (the game faults at the array read, before it stores the label, Read). A span whose first corner
  lies past its second writes no cell and starts nothing (Inferred: the spans are inclusive ranges, first o1..o3 and
  second o2..o4). Label 1 named by an event operand keeps one walk, the level start's, and says so.
- The walk (R2 to R6, Read). File order from the start's first instruction; no opcode is a jump or a condition; CALL
  transfers at once; RET returns after the CALL; the start's own RET ends the walk; a CALL made while 8 labels are
  open is skipped and reported; a CALL to a missing label stops the walk and is a defect (the engine would read
  offset 0 and run label 1's code, Inferred; following it would invent a second level start); LOADSCR ends the walk,
  closes the box and empties every slot. SAY and SAYAT are dialog lines, each held until FIRE; MSG is a prompt on the
  bottom line (the script does not wait); SCROLLTEXT a page (the script is not stepped until it scrolled out); ENDING
  the page of lang 547, after which every slot is empty; CREDITS the page of lang 548, while which the script goes on
  (Inferred). A dialog line after ENDING or CREDITS on the same walk is not drawn (the game waits for FIRE with
  nothing shown, Read) until a later STATE0 that counts (Inferred), and one on the level start's walk before its first
  counting STATE0 is not drawn and is a
  defect (Inferred). The engine's own bottom-line texts (Leave Area, Examine, a picked-up item's name) are never
  entries: no script instruction writes them. The walk is iterative over an explicit frame stack: at most 100,000
  instructions, 1,000 text entries and 4,096 armings, slot changes, SPAWNs and defects per walk, one walk per label. It
  is a second walker beside the level start's
  (`OblivionMobileLevelStart`); `OblivionMobileConversations.WalkSummary` and the test
  `Walkers_AgreeOnEveryLabel` keep the two in step (instruction count, end, stop rule) until a later lane merges them.
- Slots and speakers (R7 to R11, R17, Read unless marked). 25 slots. Slot 0 is the player on every walk (DESPAWN 0
  leaves it filled; a slot-0 SPAWN re-places the existing player and applies its name only on a new game, so the walk
  never takes the player's name from a script's own slot-0 SPAWN), except after ENDING, which empties all 25. SPAWN of 1
  to 24 places an actor with its name (a lang id through the script's text, an inline string, none for
  a zero word); 25 and up changes nothing; DESPAWN of 1 to 24 empties the slot, of 25 and up is a defect (not read);
  GENLEVEL empties slot 1 and leaves 2 to 24 to the random level. SAYAT: slot 0 the player; a named actor its name; an
  unnamed actor the text before its first colon, else no name; after GENLEVEL not known; slot 25 or more faults (no
  bound test); an empty slot nothing fills is a defect (with icon 0 to 4 the game faults, above 4 it keeps the name
  and camera of before, both Inferred). SAY: the text before its first colon, else no name; the text keeps its
  "Name: " prefix, as the game stores and shows it. The name and the text are joined by ": " (Inferred). The player's
  name: the FIRST SPAWN of slot 0 that label 1's walk of l01_1.scr executes (a new game loads /l01_1.scr): lang 414 in
  every build: "Champion" in 2006-7-14, U+52C7 U+8005 in the two China builds (a save stores no name; the loader sets
  the same text). An
  event start is walked from the slot table at the
  end of the level start's walk (at its stop when it stops, and the note says where).
- What depends on play is said, never guessed (R8b, R12, R15, R19, R20). A slot empty at level start that other
  starts fill speaks with the names they place, "placed by start label N; depends on play", and is no defect. A slot
  an event takes from the level start names every other start that SPAWNs, DESPAWNs or GENLEVELs it, and the level
  start's own change of it after its first STATE0 (an event can run before that change). An event start can run whole
  between two lines of another start, from the level start's first counting STATE0 on (an over-approximation while
  player input is off). A STATE0 while PLEASEWAIT's lock is held does not count; when the level start's walk runs no
  counting STATE0 every event start never runs (events run in state 0 only; a bound key runs in any state). A death
  start runs when its actor dies in combat, at most once for that actor (Inferred); the player's death label and the
  Continue respawn were not read. ONDEATH on a slot that holds no actor as the walk fills the slots faults in the game:
  a defect that names any start that fills the slot.
- Whether a start repeats (R14; cells as stored operand pairs, BMT's reading). Per arming instruction, over the cells
  of its span, the last write on the START's own walk decides: no cell still armed is "once per load of the script";
  all, "repeatable"; some, "repeatable on K of N cells"; a walk that ends at LOADSCR is once per load whatever the
  cells (the line of a GENLEVEL label of such a start says so too, in place of "whether it repeats is not known"); a
  walk that stops makes
  every line of its start "not known: its walk stops at OFFSET", so that start counts as able to run again. An arming
  instruction that the walks of several starts execute is one line naming them all; an arming start
  that can itself run again arms the start again (said on the line). A start can run again when its own lines say so
  (repeatable, partly repeatable, not computed, generated, the player's death), or when its arming instructions run
  on the walks of two or more starts or of a start that can itself run again: a fixed point, grown until a pass adds
  nothing (at most 255 passes for at most 255 starts; a start whose walk ends at LOADSCR never counts). A death label
  that two or more ONDEATH
  instructions set on different actors can run once for each of them, and counts as able to run again (none in the
  two builds read, 2006-7-14 and 2007-9-10). The level start reads "once each time the script is loaded". Any other
  start's value, in this order: never runs; not known when a repeat test is past its bound (4,096 cells per span,
  10,000 trigger writes per walk, 1,000,000 cell tests per script) or when the start's walk stops (what the game does
  after the stop is not walked); once per load of the script when the walk ends at
  LOADSCR, whatever kind of start it is (every run reaches the LOADSCR, which replaces the script); not known for a
  generated start and the player's death; yes, or yes on N of M cells; once each time it is armed ("set on the
  deaths of N actors" for a death label set on two or more actors, else "armed on the walks of N starts" for two or
  more arming starts, else "start label S can run again" for one; depends on play; a death or key start takes this value
  by its
  ONDEATH or BINDKEY instructions in the same way); once per load of the script.
- China (R16). 2007-9-10 draws a fixed five-character name, U+963F U+5361 U+6258 U+4EC0 U+795E, in place of a slot
  name "Akatosh" (slot names only; matched in the class bytes, not decoded): the note gives both. Both China builds
  replace a MSG text equal to "Jump", "Pull Lever", "Talk", "To Goblin Nest", "To Prison Sewers", "To Surface", "Key
  Acquired" or "To Temple", and 2007-9-10 also "BUY" and "SELL", by a fixed Chinese text at draw time; those Chinese
  texts were not decoded (Open). The box draw, its close key, CAMFOLLOW, CAMCENTER and the text page were not read in
  the China builds and are taken as 2006-7-14's. 2007-9-10 has one text table and no overlay.
- **One OMCV record per conversation** (`041ab6557`; the record's form is BMT's). A start whose walk reaches at least
  one dialog line is one record: 75, 75 and 78 in 2006-7-14, 2007-9-20 and 2007-9-10, their walks holding 199, 199
  and 208 dialog lines (Measured, measure-out-3.txt M1 lines 133, 210, 287). A start whose walk holds prompts or
  pages but no dialog line gets none (l12_12's ENDING start in 2006-7-14). FormID: domain 0x4E with index bits 23
  and 22 both set (an OMTX index sets neither, an OMAC index bit 23 alone, a definition block index bit 22 alone),
  under them the 22-bit name hash of `script|start label` (the script's file name, the label in decimal); no two
  identities share a hash in any build (Measured, M6 lines 496-498), and the record source refuses a collision by
  name. EditorID: the script's stem, `_Conversation` and the start label in two digits (`l01_1_Conversation25`); two
  stems that differ only in characters the EditorID rule turns into `_` would give one EditorID (no retail name does;
  the record source checks FormIDs, not EditorIDs). FULL name: the first dialog line as the game shows it ("Name:
  text"; "(the player): text" when no new-game SPAWN names the player; the text alone for a SAY or a speaker without a
  name), shortened to 60 characters. Fields, in this order, each the conversation reader's own text: `Script`,
  `StartLabel`, `Starts` (one line per arming instruction, at most 32, then "and N more armings"), `Repeatable`,
  `DialogLines`, `Prompts`, `Pages`, `Speakers` (the names shown, in first-line order, joined by "; ", or "(none)"),
  `Lines` (one line per entry: `N. NAME: "TEXT"  [MN at O, label L, lang I; speaker note]`, `N. (prompt) "TEXT"  [...]`,
  `N. (page) "TEXT"  [...]`, and in a level start's lines the marker of its first counting STATE0 when the script has
  another start), `Labels`, `End`, `BetweenLines`, `Defects` (only when it has any, one per line) and
  `AuditConfidence` (the 2006-7-14 sentence; the China builds add what was not read in them). The script record
  (OMSC) gains, after its definition-block fields and before its `Lang{id}` fields, `Conversations` (the EditorIDs of
  its records, "(none)", or "(not read: the script is above the listing's size limit)"), then `UnreachedDialogLines`
  and `ConversationDefects` (each only when it holds any; the defect of a walk that makes no record names its start).
  Retail: no record carries `Defects`; only l06_6_ba names unreached lines (two SAYAT); only l01_1 carries a
  conversation defect, the ONDEATH on slot 5 on the walk of start 12 (Measured: M2 lines 367-375, M7 lines 499-507,
  M17 lines 693, 713, 733; no DESPAWN names a slot past 24: the listings hold 5 DESPAWN lines in 2006-7-14 and 9 in
  2007-9-10, every slot 1 to 17). Size: the records of one script print up to 255 starts of 1,000 entries each, an
  entry holding its text (cut at 2,000 source characters, longer when escaped) and its speaker's name (not cut), so
  the record source bounds their sum: the `Lines` texts kept for one script's records hold at most 1,048,576
  characters together, taken in start label order, and a conversation whose text would pass that keeps in its place
  one sentence of under 200 characters (not counted) with its length, its entry count and the budget, its other
  fields as they are, and its script record's
  `ConversationDefects` names it (BMT's bound, 2^20 because no measurement gives a script's total; retail: at most 20
  entries and 1,291 text characters in one record, Measured, M15 lines 684-689). `stats` counts the type OMCV,
  `list <JAR|its folder> -t OMCV` lists the records and `show <JAR|its folder> l07_7_cr_Conversation01` prints one
  (with `--full`, the multi-line `Starts`, `Lines` and `Defects` print as verbatim blocks after the panel). Worked
  example, 2006-7-14, `l02_2_Conversation13`: Starts `entering cells (22,19)..(24,19): enter label of TRIGRECT at 685
  (label 5), set on the level start's walk and on the walk of start label 36 (the death of slot 1); each time the
  player steps onto these cells from a cell with another enter label; once per load of the script: its walk clears
  all 3 cells (TRIGRECTCLR at 866); armed again each time start label 36 (the death of slot 1) runs (depends on
  play)` (the one instruction on two walks Measured, M18 line 781; start 36 able to run again Inferred from M18 line
  779 and the fixed point), Repeatable `once each time it is armed: armed on the walks of 2 starts (depends on
  play)` (M18 line 800 measures the value), Speakers `Champion; Martin`, Martin's lines `slot 1, empty at level start:
  placed by start label 10 (the action key on cells (23,13)..(25,13)), SPAWN at 779 (depends on play)`. Not looked
  at: nobody has looked at the records in the app, and no view steps through a record's lines. Tests:
  OblivionMobileRecordSourceTests (`Conversations_BecomeOneRecordEach`, `ConversationDefects_AreFieldsOnTheRecords`,
  `ConversationLinesBudget_KeepsWholeTextsUpToItsEdge`); Bucket B: OblivionMobileConversationRecordRetailTests (the M1
  census of every build, the four worked examples, the measured repeat values, the speakers other starts place, the
  defect census, the China notes, the player's name and the build's AuditConfidence, and a census of the repeat
  values, the longest fields and the largest script total pinned from its first run).
- Measured (TestOutput/mobile-20261111/OM-DIALOGUE/measure/measure-out-3.txt, M1 to M18, the three builds 2006-7-14,
  2007-9-20 and 2007-9-10): 75, 75 and 78 starts whose walk reaches a dialog line; 201, 201 and 210 SAY and SAYAT,
  all outside dead bytes, 199, 199 and 208 of them executed on those walks; 2 no start reaches in each build
  (l06_6_ba's two SAYAT); no line is reached by two (start, reach) pairs; 18 lines in each build speak for a slot
  empty at level start, each with one filling start (l02_2's Martin by start 10, l06_a's Rufus, l09_9's Spirit), and
  none without; one ONDEATH on an empty slot in each build (l01_1 label 12, slot 5; the slot may be filled by a start
  the seed does not see); the deepest walk 5; no CALL to a missing label, none skipped; no undone arming; no start
  value out of range; one Akatosh line (2007-9-10 end_16 at 809); at most 20 entries for one start; at most 26
  armings of one start when each (instruction, arming walk) pair counts (l02_2 label 7, whose Starts field holds 18
  lines, one per arming instruction).
- Limits. L1: an event start is walked as if pushed at depth 1 (at run time it pushes onto the current depth). L2:
  the seed is the level start's end; other starts' changes are named, not applied. L3: a cell is its stored operand
  pair (the engine's index wraps a second coordinate of H or more). L4: one text rule per script. L5: placeholders,
  box wrapping and lines per box are not modeled. L6: the China builds differ by R16 only. L7: a colon at position 0
  names "" (printed `""`). L8: a line after the point where a walk stopped at one of its bounds is reported as "no
  start of this script reaches this line"; that is true of BMT's walk only. L9: the 2007-9-10 Akatosh note is given
  for a slot's own name only, not for a name another start places. L10: a start armed in two
  different ways (one actor's death and a trigger, a key and a death or a trigger, two keys) can run once for each,
  and reads "once per load of the script"; its value counts arming starts and the actors of its ONDEATH instructions
  only (no retail label is armed so in the two builds read, 2006-7-14 and 2007-9-10; 2007-9-20 not read). Worst case:
  1,000 entries of about 4,100 characters each (a 2,000-character text can double
  when escaped). Not compared: no walk was checked against a running game. Open: whether a death label survives the
  Continue respawn, and whether a dead actor can die again. Tests: OblivionMobileConversationsTests,
  OblivionMobileScriptListingTests, OblivionMobileRecordSourceTests.ScriptListing_NamesThePlayerFromTheNewGameScript;
  Bucket B: OblivionMobileScriptListingRetailTests (the note on every line, the worked lines, the note census).

## Oblivion mobile: definition blocks

- **Every definition block but the actor templates is a record of its own, its keys named** (`893bb1412`, the decoder
  part `e8d6f39ba`; the game's ten block readers Read in the three builds' javap listings as a behavior oracle by
  the audit of 2026-11-13 and again for fifteen questions and six contradictions on 2026-11-16; counts Measured). A
  .scr starts with blocks `1E kind ... 1F`; each fills one row of a game table, which the scripts and the menus read.
  Nine record types (FormID 0x4E, index bit 22 set and bit 23 clear, a 22-bit hash of `script|kind|row|ordinal`, the
  row "-" for kind 7 and for a keyed block without key 0): kind 1 Armor `OMAR`, 2 Potion `OMPO`, 4 Weapon `OMWE`, 5
  Player Class `OMCL`, 6 Pickup `OMPK`, 7 Shop Stock `OMSH`, 8 Spell `OMSP`, 9 Level Generator `OMLG`, 10 Loot Drop
  `OMLD`. Kind 0 (Actor Template) stays the OMAC records; kind 3 has no reader. EditorID: the script's stem, the kind
  and the row in two digits (`startup_Weapon01`, `l01_1_LevelGenerator01`), `_none` for a keyed block without key 0,
  the ordinal for kind 7 (`l12_12_ShopStock1`), `_2` and up for a second block of one kind and row. FULL name: the
  item's resolved name (kinds 1, 2, 4, 5, 8), what a pickup gives (kind 6). Retail: 550, 550 and 551 block records
  in 2006-7-14, 2007-9-20 and 2007-9-10 (Measured, the main session's bounded decoder of the unpacked builds,
  2026-11-16), by type 41 OMAR, 10 OMPO, 36 OMWE, 8 OMCL, 248 OMPK, 13 or 14 OMSH, 9 OMSP, 13 OMLG, 172 OMLD (the block
  censuses OblivionMobileScriptRetailTests and OblivionMobileChinaScriptRetailTests pin), 1,186, 1,186 and 1,229
  records in all (1,261, 1,261 and 1,307 with the conversation records since `041ab6557`); no two identities share a
  22-bit hash in any build (Measured, the same decoder). `stats` counts
  the nine types, `list <JAR> -t OMWE` lists one, `show <JAR> startup_Weapon01` prints its fields; the OMSC
  `Listing` prints the same fields on each block line (`block at 21: kind 4 (Weapon): Row=1; Name="Iron Sword"; ...`),
  replacing the `key N=value` form, and
  adds a line for the script's one pickup list and one for definition bytes the game never reads. Nobody has looked at
  the records in the app.
- Fields, in this order: `Script`, `Offset`, `Length`, `Kind` ("4 (Weapon)"); the marks (below); one field per key the
  block names, ascending, under its FIELD KEY: the audit's label with its words joined and capitalized and its
  punctuation dropped (the labels verbatim in the table below), a key no build reads as `KeyN` with "(not read by any
  build)"; the derived fields of the kind (`Use` on potions, `CharacterSheetName` on classes, `Gives` on pickups,
  `Ranks` on spells, `Reached` on loot rows, `PairCount` and `CategoryItem` on shop lists); `AuditConfidence`, naming
  every key whose label the audit holds at medium confidence. A value needing no gloss is an int, anything else text:
  prices "40 gold (sells for 10)" (price >> 2, Read), item rows "1 (Iron Sword)" through startup.scr's table and text,
  a weapon row 0 "0 (none: the game gives nothing for weapon row 0)" (Read in the English give and class apply; that
  nothing enters the inventory Inferred), attributes "10 (shown as 30)" (the game shows them times 3, Read), unit
  glosses where a reading gives the unit. Keys a block does not name are 0 in the game and are not shown, except a
  missing key 0, shown as "0 (the block names no row; the game copies it over row 0)". A pickup's weapon, armor or
  potion key of 0 prints "0 (not set)": the game skips it and tries the next key.
- The key table (field key, the audited label, the audit's confidence: H high, M medium, U read by no build). Kind 0
  (listing only): 0 Slot; 1 SpriteSet (Sprite Set); 2 Level; 3 Strength; 4 Intelligence; 5 Willpower; 6 Agility; 7
  Speed; 8 Endurance; 9 Personality; 10 Weapon; 11 Armor; 12 Key12 (U); 13 Team; 14 DetectionRange (Detection Range);
  15 AttackRange (Attack Range); 16 Key16 (U); 17 GrowthProfile (Growth Profile); 18 CombatStyle (Combat Style, M);
  19 Spell; 20 AttackInterval (Attack Interval). Kind 1: 0 Row; 1 Name; 2 ArmorType (Armor Type); 3 BodySlot (Body
  Slot); 4 ArmorRating (Armor Rating); 5 to 8 Key5 to Key8 (U); 9 Price. Kind 2: 0 Slot; 1 Name; 2 RestoreHealth
  (Restore Health); 3 Magicka; 4 CuresPoison (Cures Poison); 5 Duration; 6 AttackBonus (Attack Bonus); 7 ArmorBonus
  (Armor Bonus); 8 DefenseBonus (Defense Bonus); 9 Key9 (U); 10 DamageBonus (Damage Bonus); 11 StrengthBonus
  (Strength Bonus, M); 12 Key12 (U); 13 Price. Kind 4: 0 Row; 1 Name; 2 WeaponType (Weapon Type); 3 AttackRating
  (Attack Rating); 4 to 6 Key4 to Key6 (U); 7 Price. Kind 5: 0 Slot; 1 Name; 2 Skills; 3 Spells; 4 StartingWeapon
  (Starting Weapon); 5 StartingArmor (Starting Armor); 6 Speed; 7 Strength; 8 Intelligence; 9 Willpower; 10 Agility;
  11 Endurance; 12 Personality; 13 AttackRange (Attack Range); 14 DetectionRange (Detection Range, M). Kind 6: 0
  Slot; 1 Key1 (U); 2 Gold; 3 Weapon; 4 Armor; 5 Potion; 6 Key6 (U). Kind 7: byte pairs, Category and Item (H), shown
  together as CategoryItem. Kind 8: 0 Slot; 1 Name; 2 Effect; 3 NoviceMagnitude (Novice Magnitude); 4
  JourneymanMagnitude (Journeyman Magnitude); 5 MasterMagnitude (Master Magnitude); 6 Duration; 7 TargetHelpText
  (Target (Help Text)); 8 NoviceLevelHelpText (Novice Level (Help Text)); 9 JourneymanLevel (Journeyman Level); 10
  MasterLevel (Master Level); 11 NoviceCost (Novice Cost); 12 JourneymanCost (Journeyman Cost); 13 MasterCost (Master
  Cost); 14 Range. Kind 9: 0 Slot; 1 Rows; 2 Columns; 3 WallTile (Wall Tile); 4 FloorTile (Floor Tile); 5
  EdgeTileNEWallOnS1 (Edge Tile NE (wall on s - 1)); 6 EdgeTileSWWallOnS1 (Edge Tile SW (wall on s + 1)); 7
  EdgeTileSEWallOnF1 (Edge Tile SE (wall on f + 1)); 8 EdgeTileNWWallOnF1 (Edge Tile NW (wall on f - 1)); 9
  CornerTileNWallsOnS1AndF1 (Corner Tile N (walls on s - 1 and f - 1)); 10 CornerTileEWallsOnS1AndF1 (Corner Tile E
  (walls on s - 1 and f + 1)); 11 CornerTileWWallsOnS1AndF1 (Corner Tile W (walls on s + 1 and f - 1)); 12
  CornerTileSWallsOnS1AndF1 (Corner Tile S (walls on s + 1 and f + 1)); keys 5 to 12 M for their compass words, the
  wall-side rule H; 13 EntranceAndExitTile (Entrance and Exit Tile); 14 CorridorWidth (Corridor Width); 15
  BranchLimit (Branch Limit); 16 BranchChance1InN (Branch Chance (1 in N)); 17 SpawnTemplate (Spawn Template); 18
  SpawnCoordinateLimit (Spawn Coordinate Limit); 19 SpawnChance1InN (Spawn Chance (1 in N)); 20 ScriptPickupList
  (Script Pickup List). Kind 10: 0 Slot; 1 Pickup; 2 RollDivisor (Roll Divisor); 3 Stock. Every key not marked is H; a
  key whose label is the field key itself is not repeated. Note: the rule drops the sign of "s - 1" and "s + 1" in
  the kind 9 keys; the label keeps it.
- Engine rules the records show (Read in the audit unless said otherwise): a block REPLACES its whole row at its 0x1F
  and the LAST key 0, read as a signed byte, selects the row (key 0 prints that signed value); a keyed block with no
  key 0 is copied over row 0 (Read in the kind 9 and 10 readers, the others from the audit's tables); a repeated
  non-list key keeps its last value. Kinds 0, 1, 2, 4, 5, 6, 8 and 9 keep their rows across a script load; 7 and 10
  are emptied at every load. Kind 9 key 20 entries join ONE list per script (10 entries; the counter restarts only at
  a script load), so the OMSC record carries `ScriptPickupList` and each generator says which entries it appends.
  Kind 5 keys 2 and 3 and every kind-7 byte are signed bytes (the reader reads them so since `e8d6f39ba`; no
  retail value moves). A block of a kind no reader handles (3, 11 and up) ends the block section: it and every later
  block stay unread; the OMSC record then carries `UnreadBlockKind` and `UnreadDefinitionBytes`, the listing an
  "unread from" line (none in retail). Kind 6 tries gold, then ARMOR, then the weapon, then the potion; only the first
  set key gives anything. Kind 7 categories are the shop's numbering (0 weapon, 1 armor, 2 potion).
- Marks (none on any retail block, Measured): `LoadError`, a row negative or past its table (25, 42, 11, 37, 9, 25,
  10, 10, 30 rows for kinds 0, 1, 2, 4, 5, 6, 8, 9, 10: the loader throws, Read); `StringLoadError`, a block string of
  128 bytes or more (the game reads its length as a signed byte and its load fails, Read; BMT reads and shows it);
  `ShopStockLoadError`, a kind-7 block of more than 98 data bytes (the game's list holds 98 with its -1 terminator,
  Read; that writing the terminator then fails the load is Inferred from the array size; this reader's own bound stays
  100, and since it reads whole pairs only 100 can occur, Inferred from the reader; above 100 the reader still
  throws); `RewrittenBy`, a later block of the same kind and row; `ReplacesShopList`, a second kind-7 block (each
  restarts the list, Read in English); `RepeatedKeys`.
- What the answers of 2026-11-16 changed in the audit (RESULT is TestOutput/mobile-20261111/OBL-BLOCKS/RESULT.md;
  ANSWERS and CHECK are OM-BLOCKS/spec/ANSWERS.md and CHECK.md): (1) spell Duration is also read for effect 2, which
  falls into effect 4's loop (RESULT 205; ANSWERS Q3; CHECK point 1, ANSWERS right); (2) combat style 2 vanishes and
  reappears near the player under a timer (visible again only after the timer has fallen 1000 below 0; a successful
  reappearance restarts it at 2000 to 3999), not "every 2 to 4 s" (RESULT 85; ANSWERS Q7; CHECK point 2, ANSWERS
  right); (3) a projectile's damage is read again at the hit from the caster's readied spell, by the caster's level
  then, halved for a non-player caster (RESULT 202, incomplete; ANSWERS Q2; CHECK point 3); (4) an 11th entry of a
  script's level list fails in the script loader, and separately the generator can read past ten non-zero entries if
  an eleventh spawn point is placed (the audit's re/kinds-levels.md 307; ANSWERS Q9; CHECK point 4, both partly);
  (5) a row lookup past a table walks on to the later tables, kind-9 rows 25 to 29 included (RESULT 333, incomplete;
  ANSWERS Q11; CHECK point 5); (6) a class's detection range of 0 becomes 300 by the template apply's default at the
  player's first spawn, not as a class value (RESULT 117; ANSWERS Q15; CHECK point 6, both partly, the spawn order
  Read by CHECK); (7) weapon row 0 is an engine rule (RESULT 319, 450; ANSWERS Q8; one reader); (8) the two shifted
  instructions of the 2007-9-10 cast are its two `ldc_w` loads (RESULT 431; ANSWERS section 2 item 6; one reader).
  The records print CHECK's sentence where CHECK and ANSWERS differ.
- The loot roll (Inferred, never printed on a record): one unbounded `nextInt()` per death of an actor with the loot
  flag (Read); rows are tested from slot 1, a row with Pickup 0 ends the walk, a row is taken when the number is a
  multiple of its divisor and its stock is above 0 (Read, all three builds). Assuming a uniform draw over 2^32 values
  (the handset's Random is not in the JAR: Open), the first live row of divisor N is taken with probability 1/N to
  within 1 part in 2^32 (exactly 1/4 for N = 4; for N = 3, 1,431,655,765 of 4,294,967,296); a later row k when N_k
  divides the draw and no live earlier divisor does, for pairwise coprime divisors (1/N_k) times the product of
  (1 - 1/N_j) over the live earlier rows (7, 5, 3 give 1/7, 6/35, 8/35); a row whose divisor equals, or is a multiple
  of, an earlier live row's is never taken while that row has stock. A row with divisor 0 makes the game divide by
  zero when it is tested (Read); `Reached` says so for a later row. Retail divisors: 3, 4, 5, 6, 7 on 25, 22, 32, 33
  and 60 rows of each build, none 0, every loot block with a divisor (Measured).
- Measured on the three builds (the decoder above; measure-out.txt and measure2-out.txt under
  TestOutput/mobile-20261111/OM-BLOCKS/measure/): kinds 1, 2, 4, 5 and 8 only in startup.scr; no block names key 0
  twice or lacks it, repeats a key, rewrites a row, or shares a script with a second shop list; level lists of 2, 4 or
  6 entries in seven scripts (l01_1, l01_1b, l01_1c, l01_1r 1, 2; l04_4r 1, 2, 1, 2; l06_a and l06_b 1, 2, 3, 4, 3, 4);
  shop lists of 50 bytes, 52 in l10_10_cr, l11_11_cr and l12_12; combat styles 0, 1, 2, 3 on 6, 3, 3, 4 templates
  (2007-9-10: 6, 4, 3, 5); potion durations 120000 and 300000 twice each (the Help page shows 120 and 300 seconds; the
  16-bit store holds -11072 and -27680, so the potion's own expiry never fires, Read in English); spell durations 15000
  once and 30000 three times; no potion key 11 and no class key 14; no block string of 128 bytes or more and no row
  outside its table. 2007-9-10 inserts template row 5, so each of its 13 generators names a template one higher.
- Limits. The level start and the listing's PLACELOOT gloss still choose a pickup row by the FIRST key 0; the records
  use the LAST (no retail block has two). A record shows the block as written; what the game holds at a moment also
  depends on SETLEVEL, SETATTR, RESETTMPL and rows earlier scripts left (a reference across scripts says so). Kind-0
  blocks have no record of their own (OMAC holds the startup.scr rows; the listing shows each block). Answers read in
  one build or by one reader carry that limit: the potion duration path and the weapon row 0 rule were read in English
  only; the China give, expiry and hit routines were not read. Still Open: whether the handset's Random follows the
  documented generator; whether a dead actor hit again within its last 250 ms rolls twice; what the effect pool kinds
  0, 8, 9, 10 draw; the 2007-9-20 hit routine and the China hit routines above their line 694; the unit of the
  elapsed time (so "ms" and "seconds" are Inferred); whether anything recomputes maximum magicka after a potion
  expiry; combat style 2's timer at construction, whether a hidden actor keeps attacking, what its casts do from far
  away and what the two tested layers are; the scamp's team under effect 2's poison; whether the game recovers from a
  loader failure; whether a level can place an eleventh spawn point; the China generators; what callers do with a
  foreign or missing row; how a .cml stores frame ids of 128 or more; what follows two negative map sizes; the readers
  of kinds 0, 1, 2, 4, 5, 6, 8 for a repeated key and a missing key 0 (taken from the audit's tables); whether a
  template row passed to a spawn can be missing; whether another lang id holds a text equal to lang 158's (a potion
  whose name does is used at once in the instant path; for a timed potion the record says Open).
- Tests: OblivionMobileBlockFieldsTests (default suite, every value worked from synthetic bytes), the block-line pins
  of OblivionMobileScriptListingTests, two synthetic facts of OblivionMobileRecordSourceTests; Bucket B:
  OblivionMobileBlockRecordRetailTests (the counts and values above in the three builds),
  OblivionMobileRecordSourceRetailTests and OblivionMobileChinaRecordSourceRetailTests (the totals).

## Oblivion mobile: what the scripts place at level start

- **Explore > Maps draws each script's start on the level it loads** (`27ef9b8f2`; javap listings Read, corpus Measured
  2026-11-12). The start of a script is exact without running it: the loader CALLs label 1, CALL is immediate, RET
  resumes after it, a push past depth 8 is skipped, and only RET, CALL and LOADSCR move the read position (no jump, no
  condition), so label 1's walk through its CALLs is what runs, in order. ⚠ From STATE0 on, a player event can run a
  whole label first. A cell operand pair (first, second) indexes first * H + second (H = header byte 1, no range
  check): first is BMT's column i, second the row j, and a second of H or more wraps into the next column. TRIGRECT
  spans first o1..o3 and second o2..o4, both inclusive; the third label is the ACTION key's, and the action lookup
  reads signed bytes, so only 1..127 run (0, 254 and 255 never). A world position (x, y) is cell (x >> 7, y >> 7)
  and map point ((x - y) >> 3, (x + y) >> 4). Slot 0's SPAWN re-places the existing player (name and template only
  on a new game). Templates and their .cml names live only in startup.scr; a pickup is a row of the script's own
  kind-6 table (key 2 gold, else 4 armor, 3 weapon, 5 potion; the OMPK records since `893bb1412`). A walk that runs
  GENLEVEL places nothing on the .jtm.
  One checklist layer per script that places something, shown at open only when it is the level's only one (the
  owner's rulings of 2026-11-13 and 2026-11-15; nothing is stored); actors are dots where they are placed, a later
  walk target is a fact (the sprite anchor is not read). Retail, the 2006 and 2007-9-20 builds: 26 layers on 14
  levels, 178 actors, 70 regions (9 exits), 40 pickups, 18 respawn points; 2007-9-10: 27 on 15, 216, 69 (8), 40, 19.
  Bucket B: OblivionMobileWorldScriptLayerRetailTests.
- `classic map export <JAR|its folder> --world-entry oblivion-mobile/level/<stem> --colors annotated [--script NAME]
  -o <dir>` (`27ef9b8f2`; Read in `OblivionMobileMapCommandSupport.ExportAnnotated` and `ClassicCommand`) writes one
  new PNG, named for the entry id with every character but a letter, digit, `_`, `-` and `.` made `_`, then
  `_annotated.png` (`oblivion-mobile_level_l02_1_annotated.png`), and prints its scale and the scripts drawn. It draws
  the map document of Explore > Maps with the layers the GUI shows at open (`DefaultLayers` of
  `MobileWorldMapCommandSupport`: every initially visible layer, the first visible member of an exclusive group),
  so a script layer is drawn only when it is the level's only one; one pixel a screen pixel with a 16-pixel margin
  on each edge, reduced only to fit 4,096 pixels. `--script NAME` (a stem or a `.scr` file name, in any case; help
  `Cli_ClassicCommand_CreateMapExportCommand_scriptOption_Help`) draws that script's layer in place of the default
  script layers. Refused with exit 1 before anything is written (`ClassicCommand.Guarded`): `--script` without
  annotated ("--script requires --colors annotated."), annotated without an Oblivion mobile entry ("--colors
  annotated requires --world-entry oblivion-mobile/level/STEM."), an empty or path-shaped name ("--script requires a
  script stem or filename from this level."), a name with no placing layer on the level ("The level has no
  starting-placement layer for script NAME."), `--scale` and `--storey` (the textures mode's refusals), and an
  existing output ("The output exists and is never overwritten: PATH"). `--colors textures`, the default, writes the
  same pictures as before; any other mode is refused ("Oblivion mobile --colors takes textures (the default) or
  annotated; MODE is not available."). A region's exit script is the one its enter or leave label loads, else its
  action label's only when that label is 1 to 127 (`OblivionMobileStartRegion.ExitScript`; the integrator's
  correction in the same commit). Run by the integrator (2026-11-15), in its words: "All 93 focused cases PASS 0 skip
  in 21.33s, including the three original builds, corrected reader/map boundaries and 17 new CLI behavior cases", and
  "Original English JAR exports all PASS and were viewed at their native map sizes": level l02_1 (992 x 512) "shows
  its sole script layer", and level l01_1 (1680 x 856), exported twice, "keeps ambiguous layers hidden until explicit
  l01_1.scr selection and then shows the added regions/markers. These are CLI map exports, not GUI screenshots or
  original-game frame parity."

## Oblivion mobile: atlases as sprite sets

- **A .cml shows as the frames the game cuts from it** (`70200ea3c`; loader and draw routine Read in the three javap
  listings, corpus Measured 2026-11-12 and measured again 2026-11-16 with the same output). `sprite render` and
  `sprite info` take a loose .cml (its sheets read from its own folder, taken as the JAR root) or a JAR entry with -e
  (sheets from the same JAR); Explore > Assets lists a .cml as a sprite set (tile: the first frame), reads its sheets
  from its own folder first and names a missing sheet. Labels: eKK for a whole-image entry, eKK_sSSS_idIII_fFF for a
  sprite frame (entry, sprite ordinal in its entry, sprite id, frame): three 2007-9-10 atlases repeat an id inside one
  entry, so an id label collides. ⚠ Every frame is cut through its ENTRY: the entry's palette pairs recolor the sheet
  first, so l03_l3.cml's two listings of common_walls.png give two pictures and the 2007-9-10 character sets show the
  game's colors (oh_empguard.cml: 44 of 50 frames differ from the stored colors); a sheet PNG on its own keeps its
  stored colors. A frame is a box of its stored width and height; pixel (c, r) is sheet pixel (sx + c, sy + r), or
  (sx + w - 1 - c, sy + r) when mirrored (Read: the placement, the stored dx added unchanged; Inferred from the MIDP
  Sprite and Nokia DirectGraphics contracts: column sx + k lands at w - 1 - k; not run on a handset); a pixel past the
  sheet's edge stays transparent (the engine clips to the box). An entry without sprites is one frame, its WHOLE PNG
  at the PNG's size from (0, 0), unclipped and unmirrored, whatever rectangle its block states (the loader overwrites
  the stored size); its id is the block's, or the entry's default id when the block's is absent or 0 (no retail block
  stores 0). ⚠ Level drawing still cuts such an entry by its block's rectangle and draws nothing for one without a
  size; only 2007-9-10 /b.png (l01_1.cml entry 7, id 99, a 62 x 17 PNG, a block without a size) differs, and no stored
  cell and no SETTILE places id 99. /4.png (startup.cml entry 3) gives no frame: the loader skips it. A sprite whose
  id an earlier one has is listed with "never drawn by the game" (lookup takes the first). Offsets are the stored
  (dx, dy); an actor's body is placed from the bottom of its sprite's FIRST frame, which the actor list composes
  (section "Oblivion mobile: actor templates"). The loop
  flag is never played: `sprite info` names it ("loop flag set" or "loop flag not set") for a sprite of two or more
  frames, and the cut states no animation, so Explore > Assets shows no Play toggle for a .cml (Read in the code; not
  seen in the app). In the game the actor stepper (one step per 125 ms in 2006-7-14 and 2007-9-20, 200 ms in
  2007-9-10) wraps a sprite whose flag is 1 and holds any other at its last frame; effects never read it (oh_magic.cml
  kinds 1, 3, 5 and 7 are freed at the last frame, the others wrap). Frames cut (2006-7-14, 2007-9-20, 2007-9-10):
  619, 619, 1,417 from 21, 21, 31 atlases (the 1,417 include 4 never drawn). The retail counts and hashes the tests
  pin come from a Python walker of the same JAR bytes (its own PNG decoder), not from the running game. The tests
  passed in the Mobile session's own build copy (a separate clone at `fd09d435e` with the Shared pin `8010d7ff`, the
  package and its two Resources.resw edits applied, whose eight paths the commit holds byte for byte by the Mobile
  session's comparison; Fast profile, November 16): 8,338 tests of the classes it named, 2,284 passed, 0 failed,
  6,054 opt-in skipped; with `RUN_BUCKET_B=1` the package's three classes 28 of 28, and the OblivionMobile and Sprite
  classes 647, 638 passed, 0 failed, 9 skipped. Two Development analyzer builds of that copy (before and after the
  package's review fixes) gave 0 errors; the Full analyzer profile was not run. The integrator committed `70200ea3c`
  without a build of its own, and no build of it on the tree's Shared pin `7728388c` is recorded; nobody has looked
  at a .cml tile or its frames in the app window. Bucket B: OblivionMobileAtlasSpriteRetailTests.

## Oblivion mobile: actor templates

- **The Actors tab lists startup.scr's actor templates, each drawn standing through its own atlas** (`f6c85d836`; the
  game's block reader, actor constructor, facing setters, actor draw and atlas loader Read in the three builds' javap
  listings as a behavior oracle, 2026-11-12 and 2026-11-16; corpus Measured 2026-11-12). Explore a JAR or its unpacked
  folder, Actors tab: one row per template, `oh_dremora (template 10)`, in row order: 20 in 2006-7-14 and 2007-9-20,
  23 in 2007-9-10, which inserts row 5 (`/oh_npc.cml`, only key 13) and shifts the rows after it, so a row number does
  not name the same actor across builds. The template has no name of its own: the name over an actor comes from each
  SPAWN, so the names are a stat. `stats` counts the family OMAC; `list <JAR> -t OMAC` and `show <JAR> Template10`
  print the records. `classic actors export <JAR|its folder> -o <dir>` writes each template's four standing facings
  as PNG files (since `7235dbce5`; section "Stormhold and Dawnstar: the actors' pictures"); `sprite render` writes the
  frames the pictures are made of. Through it the facings were looked at for one template, the English JAR's
  oh_dremora (template 10), enlarged: 33 x 44, 33 x 51, 33 x 44 and 33 x 51, the sizes of the worked example below; no
  other template's facings were looked at, and not in the app window.
- Rows (Read): only kind-0 blocks are templates, and only startup.scr carries them in the three builds (Measured). A
  block replaces its whole row (keys it does not name become 0) and the LAST key 0 of a block selects the row; BMT's
  `OblivionMobileScriptBlock.Slot` is the FIRST field's, so the template reader takes the last key 0 itself and
  ignores rows past 24. The stats are the row as startup.scr leaves it, before any SETLEVEL or RESETTMPL.
- The join: key 1 of a kind-0 block, and key 1 of a kind 1, 2, 4, 5 or 8 block when it is inline text rather than a
  lang id, is stored at the next index of one block string table (each occurrence counted), the row keeping that index,
  and SPAWN takes the atlas as the table's entry at the row's key 1 (Read). So the atlas of a row is table[k], k the
  position of the last key-1 string of the row's last block, or 0 when that block names no key 1 (Inferred from the
  two). ⚠ The map layer's sprite set (`OblivionMobileLevelStart`, the last block's own key-1 text) differs from the
  OMAC row only for a row whose last block names no key 1: the game then spawns it with table[0]. Retail has no such
  row: each template's key 1 points to its own string (Measured; OMAC `SpriteSetFrom` is "key 1" on every row, pinned
  by OblivionMobileActorRetailTests). The table restarts at every script load; no level script carries a block string
  (Measured), and a record names one that would (`BlockStringWriters`).
- OMAC records (FormID 0x4E, index bit 23 set plus the row, beside the OMTX text records whose retail index is
  at most 12,862): `Row`, `SpriteSet`, `StringIndex`, `SpriteSetFrom`, `Atlas` ("in this install", or not), then every
  key the row names by its audited name (Level, Strength, Intelligence, Willpower, Agility, Speed, Endurance,
  Personality, Weapon, Armor, Key12, Team, DetectionRange, AttackRange, Key16, GrowthProfile, CombatStyle, Spell,
  AttackInterval; Weapon, Armor and Spell with the name of the row they select), `Spawns` and `SpawnsOutsideSlot0`
  (the SPAWN instructions of every chunk of every script that name the template, and those whose slot operand is not
  0), `SpawnNames` (resolved as the OMSC records resolve text), `SpawnFacing` 2, `Facing1` to `Facing4` and `Shadow`
  (the first-frame label `sprite render` writes, " (stored mirrored)" when the frame's flag is set, "no sprite N"),
  and `MirroredFacings` when any facing is stored mirrored. The list marks keys 12 and 16 "(not read by the game)"
  (since `c0dcd9ce7`; "(unnamed)" before), the six
  attributes (keys 3, 4, 5, 6, 8, 9) as "30 (90 in the game)" (the game shows them times 3; which six keys, Inferred
  from the row's layout) and a range of 0 as the game's default ("0 (300 in the game)", "0 (200 in the game)").
  Records: 636, 636, 678 (20, 20, 23 OMAC); with the definition block records (since `893bb1412`) 1,186, 1,186, 1,229;
  with the conversation records (since `041ab6557`) 1,261, 1,261, 1,307.
- The picture is the FOUR standing facings: the first frame of sprites 1 to 4 (facing f, animation 0: sprite id
  f + 0), each over the first frame of sprite 200, the shadow, side by side, the actors' points on one row, at the
  largest whole scale up to 4 that fits. A spawned actor faces 2 (Read, all three builds: the actor constructor
  stores 2 and nothing on the SPAWN, generator or summon path changes it), which shows it from behind, so no single
  facing is chosen. Facing 1 looks down-left, 2 up-right (away), 3 down-right, 4 up-left: Read from the facing
  comparisons, with screen y growing downward Inferred (the MIDP convention). Animation 0 has no name in the game:
  "standing" is Inferred; no walk target, no target and no attack is Read. The caption says it: "Standing, facings 1
  to 4 (down-left, up-right, down-right, up-left); a spawned actor faces 2. oh_dremora.cml."
- The shadow's place (Read in the three builds; the 2007-9-10 frame draw past its first part not re-read), with the
  actor's point at (0, 0), B the first frame of sprite f, S the first frame of sprite 200: shadow x =
  (B.w >> 1) - (S.w >> 1) + S.dx, each width halved by itself (32 and 25 give 16 - 12 = 4, where halving the
  difference gives 3); shadow y = 3 - S.h + S.dy (3 more in animations 2 and 3, not drawn); body x = B.dx, y = B.dy
  - B.h. The shadow is drawn first. English oh_dremora: facing 2 is 33 x 51 with the point at (-1, 45), facing 1
  33 x 44 at (-9, 38) (data Measured, rule Read), facings 3 and 4 33 x 44 at (-1, 38) and 33 x 51 at (-9, 45)
  (Inferred by the same arithmetic). The actor's stored width (sprite 1's first frame, halved) sizes its footprint
  only; the drawing never uses it (Read).
- Frames are cut through the atlas sprite cut (section above): each through its own entry's palette pairs, so the
  2007-9-10 characters stand in the game's colors; a mirrored frame is flipped inside its box (the flip Read, its
  placement in the box Inferred), and the caption adds "Mirrored frames placed by an inferred rule." when one of the
  four is stored mirrored.
- ⚠ Correction of the section above and of the readings before 2026-11-16: a sprite id the atlas does not hold makes
  the game's draw FAIL (Read: the draw reads the looked-up node before testing it, in all three builds; out of the
  canvas's paint in 2006-7-14 and 2007-9-20; what a handset then shows is Open); it does not draw nothing. So a facing
  without its sprite has no picture ("No sprite N."), and an atlas without sprite 200 gives no picture at all ("No
  picture: oh_magic.cml has no sprite 200 (the game's draw fails for a missing sprite id).") and never a body alone.
  oh_magic and oh_menu hold no sprite 200 (Measured); the opt-in census found every template atlas the three builds
  ship holding sprites 1 to 4 and 200 (Measured by OblivionMobileActorRetailTests), so no template names either
  (Inferred from the two).
- 2007-9-10's template 5 names `/oh_npc.cml`, which that build does not ship: no picture, and "The game cannot spawn
  this template in this build: its atlas loader fails and the game stops at its error screen." The loader and the
  error screen are Read; that a missing resource yields no data is the platform's contract (Inferred). No SPAWN
  instruction of the 2007-9-10 build names template 5 (0 of 282; Measured by OblivionMobileActorRetailTests, whose
  total equals an earlier census of that build's SPAWNs), so its `Spawns` and `SpawnsOutsideSlot0` are 0. A SPAWN
  into slot 0 loads no atlas while a player object exists (Read), which a count of instructions cannot know
  (Inferred). The template of each GENLEVEL parameter row (row[17]) is not counted, so whether a generated level of
  that build spawns template 5 is Open.
- Limits: the first frame of each facing only; the game steps a standing sprite one frame each time more than 125 ms
  (2006-7-14, 2007-9-20) or 200 ms (2007-9-10) have accumulated, and nothing here plays it. The actors a generated
  level spawns and the summoned scamp (the constant /oh_scamp.cml on the caster's row) have no row of their own. A
  partly transparent body pixel is blended over the shadow by straight-alpha source-over (Inferred; no retail sheet was
  checked for partial alpha). A picture is at most 764 x 513 pixels (a frame's size is bytes, its offsets signed
  bytes). Nobody has looked at the list in the app window. The tests passed in the Mobile session's own build copy
  (Development analyzer profile; the Full profile and the whole default suite not run). Bucket B:
  OblivionMobileActorRetailTests.
