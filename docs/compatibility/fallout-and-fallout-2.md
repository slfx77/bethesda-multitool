<!-- Generated from the matrix data; edit the data and re-render, not this page. -->

# Fallout and Fallout 2

Verified as of 2026-12-15. [All games](README.md) · [Back to the README](../../README.md#game-support)

| Release           | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| ----------------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC                | ◐       | ◐        | ◐     | ◐     | n/a  | ✓     | ◐                | ◐     |
| PC (original CDs) | ◐       | ◐        | ◐     | ◐     | n/a  | ✓     | ◐                | ✗     |

- **PC:** Steam (2023-6-13 and 2022-7-1 updates).
  - Records (◐): Prototypes with their statistics, scripts and message files as records (tests)
  - Dialogue (◐): Script conversations, checked by tests; not yet seen
  - Audio (◐): Assets plays ACM sounds; not yet listened to
  - Video (◐): MVE movies play in Assets; seen, not yet accepted
  - Mesh (n/a): 2D games; FRM sprites get thumbnails
  - World (✓): 2D by design: game art, objects
  - NPC construction (◐): Every critter listed; portraits draw (tests)
  - Saves (◐): SAVE.DAT read in CLI and Explore: player, map, date, picture (tests)
- **PC (original CDs):** Original CDs 1997-9-30 and 1998-10-22.
  - Records (◐): Prototypes with their statistics, scripts and message files as records (tests)
  - Dialogue (◐): Dialogue view steps script conversations; seen, and tested
  - Audio (◐): Assets played ACM speech; not yet listened to
  - Video (◐): MVE movies identical to Steam's; tested
  - Mesh (n/a): 2D games
  - World (✓): 2D maps from each CD's own art
  - NPC construction (◐): Every critter listed; all portraits draw (tests)
  - Saves (✗): As Steam: discs hold no save to read

## Notes

- Note: Since November 16 the original CDs are detected as installs by the executables they store uninstalled; on November 16 each was opened in the app, its records listed and its first map drawn. Their World cells are Yes since November 23: maps of both CDs were opened and draw in 2D from the game's own art.

Symbols: **✓** (Yes) works in the app; **◐** (Partial) works, with the gaps listed under the table; **✗** (No) not available; **CLI** the command line has it and the GUI does not yet; **?** (Unknown) not enough evidence yet to rate it, usually because it has not been tried on that build; **n/a** (N/A) the build has no such content; **⊘** (Unsupported) a release that is out of scope: no support is planned.

Columns: **Records**: record views, formatting and scripts; **Dialogue**: conversation trees, stepping and speakers; **Audio**: sound effects, voices and music; **Video**: movies; **Mesh**: model previews, thumbnails and animation; **World**: 2D and 3D maps; **NPC construction**: everything that decides how an NPC or creature looks: race, FaceGen, head parts, hair, body, equipment and tints; sprites in the classic games; **Saves**: saved games.
