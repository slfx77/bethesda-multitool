<!-- Generated from the matrix data; edit the data and re-render, not this page. -->

# The Elder Scrolls Adventures: Redguard

Verified as of 2026-12-15. [All games](README.md) · [Back to the README](../../README.md#game-support)

| Release | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| ------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC      | ◐       | ◐        | ◐     | ◐     | ◐    | ✓     | ◐                | ◐     |
| PC demo | ◐       | ◐        | ◐     | n/a   | ◐    | ◐     | ◐                | ✗     |

- **PC:** Steam (2026-8-31 update, open `Redguard`); CD 1998-7-24 (extract DATA1.CAB from Disc 1 first).
  - Records (◐): Summary fields; every script as text (tests), not yet seen
  - Dialogue (◐): All 150 conversation menus, each answer to its end (tests), not yet seen
  - Audio (◐): Voice lines, effects and music play; not yet heard
  - Video (◐): Smacker cutscenes play, interlaced; seen, not yet accepted
  - Mesh (◐): Textured meshes and .3DC stacks
  - World (✓): 27 maps: shaded terrain, sky, textured actors
  - NPC construction (◐): Textured rest frames; framing accepted for six Steam portraits
  - Saves (◐): Saves read in CLI, Explore: items, flags, player, objects, map state; pictures in CLI (tests)
- **PC demo:** Demo 1998-11-25.
  - Records (◐): Records as on Steam, every script as text (tests)
  - Dialogue (◐): All 46 conversation menus, each answer to its end; 172 voiced records (tests)
  - Audio (◐): 172 voice lines and 118 effects play (tests)
  - Video (n/a): Demo ships no movies
  - Mesh (◐): 3dfx meshes preview textured (tests)
  - World (◐): ISLAND in 2D (diagnostic hues) and in 3D with its 3dfx art (tests)
  - NPC construction (◐): Placed actors textured at their rest frame; not yet seen
  - Saves (✗): Demo ships no save to read

## Notes

- Note: Placed actors are drawn textured as a still of the frame the game first shows them in; they do not animate. The CD release is untested (904 of its 909 shared files match the Steam release). The demo is detected as an install: its records, voiced lines and ISLAND's 2D map read as on Steam (in code and tests; not yet opened in the app), but its 3dfx-only art is not read, so the map's surface shows diagnostic hues.

Symbols: **✓** (Yes) works in the app; **◐** (Partial) works, with the gaps listed under the table; **✗** (No) not available; **CLI** the command line has it and the GUI does not yet; **?** (Unknown) not enough evidence yet to rate it, usually because it has not been tried on that build; **n/a** (N/A) the build has no such content; **⊘** (Unsupported) a release that is out of scope: no support is planned.

Columns: **Records**: record views, formatting and scripts; **Dialogue**: conversation trees, stepping and speakers; **Audio**: sound effects, voices and music; **Video**: movies; **Mesh**: model previews, thumbnails and animation; **World**: 2D and 3D maps; **NPC construction**: everything that decides how an NPC or creature looks: race, FaceGen, head parts, hair, body, equipment and tints; sprites in the classic games; **Saves**: saved games.
