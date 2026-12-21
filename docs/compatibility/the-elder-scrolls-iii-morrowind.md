<!-- Generated from the matrix data; edit the data and re-render, not this page. -->

# The Elder Scrolls III: Morrowind

Verified as of 2026-12-15. [All games](README.md) · [Back to the README](../../README.md#game-support)

| Release                         | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| ------------------------------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC                              | ✓       | ✓        | ◐     | ◐     | ✓    | ◐     | ◐                | ◐     |
| PC (install CDs)                | ◐       | ◐        | ◐     | ◐     | ✓    | ◐     | ◐                | ◐     |
| PC (Tribunal and Bloodmoon CDs) | ◐       | ◐        | ◐     | ◐     | ◐    | ◐     | ◐                | ◐     |
| Xbox                            | ✓       | ✓        | ◐     | ◐     | ◐    | ◐     | ◐                | ?     |
| Construction Set (PC)           | n/a     | n/a      | n/a   | n/a   | ✓    | n/a   | n/a              | n/a   |

- **PC:** Steam (2026-6-15 update) with Tribunal and Bloodmoon (open `Data Files`).
  - Records (✓): Labeled fields, links, scripts; expansions load
  - Dialogue (✓): Topic tree, choices walked, expansions merged
  - Audio (◐): Voices, effects, music reach player; not yet played
  - Video (◐): 17 Bink movies decode, 14 with sound (tests)
  - Mesh (✓): Previews, thumbnails, built-in idles
  - World (◐): Terrain, objects, weather; creatures in 3D; no people drawn
  - NPC construction (◐): Built from body parts; seen, not yet accepted
  - Saves (◐): Both real saves: CLI cross-platform; Explore lists records
- **PC (install CDs):** PC CDs 2002-4-26, 2003-9-10, 2004-8-11.
  - Records (◐): Disc master read in place; records seen
  - Dialogue (◐): Disc master read in place; dialogue seen
  - Audio (◐): Every sound reaches the player (tests); unheard
  - Video (◐): Loose Bink movies decode, with sound (tests)
  - Mesh (✓): Installer models previewed and tiled (seen)
  - World (◐): Disc read in place: land and preview (tests)
  - NPC construction (◐): Actors built from the disc in place (tests)
  - Saves (◐): As Steam: CLI save view; Explore lists the records
- **PC (Tribunal and Bloodmoon CDs):** Tribunal CDs 2002-10-30, 2003-9-12; Bloodmoon CD 2003-5-1.
  - Records (◐): Expansion masters read in place (tests)
  - Dialogue (◐): Expansion topics and lines read in place (tests)
  - Audio (◐): Every sound reaches the player (tests); unheard
  - Video (◐): Bloodmoon's 10 cabinet movies decode, with sound (tests)
  - Mesh (◐): Installer models textured (seen); idles faint
  - World (◐): Bloodmoon's Solstheim land read in place (tests)
  - NPC construction (◐): Expansion actor overrides win (tests)
  - Saves (◐): As Morrowind: CLI save view; Explore lists the records
- **Xbox:** Xbox 2002-5-18; Game of the Year Edition Xbox 2003-10-21 (open `Data Files`).
  - Records (✓): Labeled values, links, scripts as on Steam
  - Dialogue (✓): Topic tree, choices walked, voice lines load
  - Audio (◐): Voices decode and load; not yet played
  - Video (◐): 8 and 18 Bink movies decode, with sound (tests)
  - Mesh (◐): Tiles, previews, dynamo clip seen
  - World (◐): Terrain and creatures in 3D; original baked maps in Assets and 2D Maps
  - NPC construction (◐): NPCs and creatures built from the disc; not yet seen
  - Saves (?): No Xbox save available to test
- **Construction Set (PC):** Discs 2002-4-18 and 2002-9-9.
  - Records (n/a): No master
  - Dialogue (n/a): No master
  - Audio (n/a): Editor discs hold no sound files
  - Video (n/a): Editor discs ship no movies
  - Mesh (✓): Textured, clips play; Guar tan (seen)
  - World (n/a): Editor disc; no master
  - NPC construction (n/a): No master, so no actors
  - Saves (n/a): Editor discs; no game, no saves

## Notes

- Note: Placed creatures draw in 3D. Placed people remain outside the Maps view. Named places from exterior cells are labeled on the 2D map. Bethesda d6bf037a7 adds View in 3D in the place inspector. It frames a linked doorway in a named cell, with a cell-center fallback. All 259 targets across Steam and both Xbox masters matched an independent read of the original CELL records. The Windows build passed. The interactive camera, Back and Forward, and shoreline checks remain open. On Xbox, both original masters were opened in Explore > Maps and the earlier Records and Dialogue verdicts apply to both.
- Note: Bethesda `27ce61f27` on Shared `3bae9a61` exposes the Xbox baked world map and named exterior and interior tiles in Assets. The original 2002 and Game of the Year discs supplied byte-identical map files to the extracted fixtures. The portable workflow listed 2,630 and 3,100 images respectively. The world map, Seyda Neen and an Akulakhan's Chamber tile from each edition matched independent pixel references after batch export. The exact focused suite passed 140 tests.
- Note: Bethesda `d82c08842` on Shared `3bae9a61` adds a Baked map layer to Explore > Maps when the Xbox map file is present. Its nine-pixel-per-cell overview registration is fitted to the original LAND grids. The cell view uses the exterior grid or the interior's NorthMarker rotation. An independent check reproduced all 154 multi-tile interiors across both Xbox discs within 0.023 world units of the stored corners. The exact Windows x64 build passed and opened the original GOTY master to Maps in Sandbox. An offscreen Win2D check on the same binary reproduced all 327,680 source pixels of the GOTY overview and Seyda Neen tile. The preceding `caf2a790a` passed 124 focused tests. Interactive layer selection, interior navigation, and the native Assets workflow remain open.
- Note: Bethesda d3c43c5e3 uses the hollow location square measured in the Steam game in 2D Maps and PNG export. Clicking any named cell's square selects its place, with one label per place in the overview. Exact export layouts matched the 106 Steam, 106 original Xbox and 126 Xbox GOTY named exterior cells at 9 and 18 pixels per cell. These checks used the Steam square style for the Xbox data. Bethesda `f19d4246b` on Shared `87b2c796` preserves one label per place across tiled exports. The original Xbox GOTY crop at 528 pixels per cell kept all 126 squares and 95 labels across four tiles. Every label used the same cell as the untiled layout. All 41 focused tests passed, and the portable and WinUI builds produced matching Core DLLs. Interactive Maps and saved PNG verification remain open.
- Note: The actual frozen Bethesda `593bae02` CLI delivery on Shared `1a117866` reproduced both real Steam Morrowind saves on Windows and Ubuntu, including all 480 report fields, 524 decoded lines and both journals. Independent raw TES3 checks matched 72 fields and all four screenshot/map pairs matched original pixels and were byte-identical across platforms. The 2003 and 2004 base CD masters exactly match the installed Steam master recorded in both saves. The 2002 base master and all three audited Tribunal/Bloodmoon installer master instances differ from the installed dependencies. CD-generated saves and the native Explore workflow remain open.

Symbols: **✓** (Yes) works in the app; **◐** (Partial) works, with the gaps listed under the table; **✗** (No) not available; **CLI** the command line has it and the GUI does not yet; **?** (Unknown) not enough evidence yet to rate it, usually because it has not been tried on that build; **n/a** (N/A) the build has no such content; **⊘** (Unsupported) a release that is out of scope: no support is planned.

Columns: **Records**: record views, formatting and scripts; **Dialogue**: conversation trees, stepping and speakers; **Audio**: sound effects, voices and music; **Video**: movies; **Mesh**: model previews, thumbnails and animation; **World**: 2D and 3D maps; **NPC construction**: everything that decides how an NPC or creature looks: race, FaceGen, head parts, hair, body, equipment and tints; sprites in the classic games; **Saves**: saved games.
