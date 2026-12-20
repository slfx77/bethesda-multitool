<!-- Generated from the matrix data; edit the data and re-render, not this page. -->

# The Elder Scrolls II: Daggerfall

Verified as of 2026-12-15. [All games](README.md) · [Back to the README](../../README.md#game-support)

| Release         | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| --------------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC              | ✓       | ◐        | ◐     | ◐     | ✓    | ◐     | ◐                | ◐     |
| PC (CD 1.0)     | ◐       | ◐        | ◐     | ◐     | ✓    | ◐     | ◐                | ◐     |
| PC demos (1996) | ◐       | ◐        | ◐     | ◐     | ✓    | ◐     | ◐                | ◐     |
| PC demos (1995) | ◐       | ◐        | ◐     | ◐     | ✓    | ◐     | ◐                | n/a   |

- **PC:** Steam (2026-8-31 update, open `DF\DAGGER`); CD re-press 1997-6-26.
  - Records (✓): 29,241 records; quest page, labeled views
  - Dialogue (◐): Quest pages with faces and sounds; talk menu is procedural
  - Audio (◐): Sounds and songs play; not yet listened to
  - Video (◐): VID and FLC movies play in Assets; seen, not yet accepted; the AVI trailers play (tests)
  - Mesh (✓): Textured mesh preview; thumbnails seen in app
  - World (◐): Towns, wilderness and dungeons with sky; textured 2D
  - NPC construction (◐): 42 creatures play the game's own animations; all billboards draw (tests)
  - Saves (◐): Saves show place, stats, spells, items, equipment, picture (tests)
- **PC (CD 1.0):** CD 1.0, 1996-9-6 (Build #165).
  - Records (◐): 29,230 records; quest page, labeled views; seen
  - Dialogue (◐): Quest pages with faces and sounds; faces not yet seen
  - Audio (◐): SOUND19 played from PACKED.DAT; songs render as Steam's (tests)
  - Video (◐): Same 36 movies as Steam and the AVI trailer play from the CD (tests)
  - Mesh (✓): Models from PACKED.DAT; animated textures play
  - World (◐): CD's own maps open (tests); unseen
  - NPC construction (◐): 42 creatures play the game's own animations; all billboards draw (tests)
  - Saves (◐): Saves show stats, spells, inventory (one save tested)
- **PC demos (1996):** Demos 1996-10-21 (Betony) and 1996-11-27 (DAGLITE).
  - Records (◐): 12,713 and 2,285 records; quest page, labeled views; seen
  - Dialogue (◐): Betony quest pages; faces untried; DAGLITE text only
  - Audio (◐): DAGGER.SND plays in Assets (tests); none heard in app
  - Video (◐): Steam's movies, byte identical; they play from both demos (tests)
  - Mesh (✓): Both demos: textured models, thumbnails, animated texture
  - World (◐): 28 x 25 world, places; wilderness refused
  - NPC construction (◐): 42 and 6 creatures play the game's own animations; all billboards draw (tests)
  - Saves (◐): October: six saves show stats, items (tests); November ships none
- **PC demos (1995):** Demos 1995-10 and 1995-11-9.
  - Records (◐): 2,121 and 2,204 records; labeled views
  - Dialogue (◐): Dialogue tab: October question, guild topics; QBN programs decoded
  - Audio (◐): Sounds and XMI songs play (tests), not yet heard
  - Video (◐): 13 movies decode as FFmpeg does (tests); unseen
  - Mesh (✓): Both demos: models textured through PAL.RAW
  - World (◐): Overlays; region 58; Jagadha in 2D and 3D
  - NPC construction (◐): Creatures drawn through PAL.RAW; spectral table measured
  - Saves (n/a): Demos cannot save; no slots ship

## Notes

- Note: The 1997 CD re-press is untested; its core data files are identical to the Steam release. Since November 16 the 1.0 CD opens as an install directly (its packed ARCH3D.BSA and DAGGER.SND are read in memory); it was opened in the app on November 16 and one of its records previewed, and its Mesh cell is Yes since November 23 (models read out of PACKED.DAT, their thumbnails, and an animated texture playing). The 1996 demos' Mesh cell is Yes since November 24 (each demo opened as an install in Explore > Assets: textured model previews and thumbnails, and an animated texture playing), and their record lists, with Betony's quest pages, were opened in the app too. The 1995 demos' Mesh cell is Yes since November 29 (both demos' models previewed and tiled in the app on November 25, textured through the PAL.RAW their FALL.EXE loads); they open as installs (detected by TEXT.RSC beside FALL.EXE, as they ship no MAPS.BSA; not yet opened as installs in the app). Their region 58 tables are read as FALL.EXE reads them (its own layout, not MAPS.BSA's): their six places are records and catalog entries, and the dungeon Jagadha opens in 2D and 3D from the five loose RDB blocks (in code and tests; not yet opened in the app); the places stay off the world map, whose PAKs do not match the 10 x 10 world the tables were authored on. The other demo cells are expectations.
- Note: The 1995 demos' fitted grid suppresses its lines at the zoom of the earlier pale-square capture. The exact portable build d3c43c5e3 resolved all 36 Betony exterior blocks. Helman's Hold in the November 1996 DAGLITE demo exported a transparent exterior. Its scene requests TEXTURE.303 and ARCH3D mesh 42000, which the demo data do not supply to the reader. The separate dungeon's start storey exported successfully. This is a portable check. The demo wilderness and current native views remain open. In Bethesda 90e2f7ffd, the same original DAGLITE exterior reports both missing assets and writes no PNG. The textured Betony map, its game-color automap and the Helman's Hold dungeon start storey match the earlier export bytes.

Symbols: **✓** (Yes) works in the app; **◐** (Partial) works, with the gaps listed under the table; **✗** (No) not available; **CLI** the command line has it and the GUI does not yet; **?** (Unknown) not enough evidence yet to rate it, usually because it has not been tried on that build; **n/a** (N/A) the build has no such content; **⊘** (Unsupported) a release that is out of scope: no support is planned.

Columns: **Records**: record views, formatting and scripts; **Dialogue**: conversation trees, stepping and speakers; **Audio**: sound effects, voices and music; **Video**: movies; **Mesh**: model previews, thumbnails and animation; **World**: 2D and 3D maps; **NPC construction**: everything that decides how an NPC or creature looks: race, FaceGen, head parts, hair, body, equipment and tints; sprites in the classic games; **Saves**: saved games.
