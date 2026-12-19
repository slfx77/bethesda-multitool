<!-- Generated from the matrix data; edit the data and re-render, not this page. -->

# The Elder Scrolls: Arena

Verified as of 2026-12-15. [All games](README.md) · [Back to the README](../../README.md#game-support)

| Release                   | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| ------------------------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC (CD v1.07; also Steam) | ◐       | ◐        | ◐     | ◐     | n/a  | ✓     | ◐                | ◐     |
| PC (floppy v1.04)         | ◐       | ◐        | ◐     | ◐     | n/a  | ◐     | ◐                | ✗     |

- **PC (CD v1.07; also Steam):** CD v1.07, 1994-10-18 (also the Steam release).
  - Records (◐): About 1,186 records, labeled with links; no scripts
  - Dialogue (◐): Town talk, shop and informant tables (tests)
  - Audio (◐): Effects, speech and music play (tests), not yet heard
  - Video (◐): FLC movies play in Assets; seen, not yet accepted
  - Mesh (n/a): No 3D models; sprites get thumbnails
  - World (✓): Textured 2D and 3D, cities, sky, light
  - NPC construction (◐): Creature sprites in Assets (tests); no actor list
  - Saves (◐): Arena's four played Steam slots read: level, map, engine state, screen (tests)
- **PC (floppy v1.04):** Floppy v1.04, 1994-3-9.
  - Records (◐): Installer read as an install: records (tests)
  - Dialogue (◐): Town, shop and informant talk from Disk 1 (tests)
  - Audio (◐): Effects and music play in Assets (tests), not yet heard
  - Video (◐): 14 movies play with Arena's fill (tests); unseen
  - Mesh (n/a): No 3D models
  - World (◐): Installer opens as an install: world (tests)
  - NPC construction (◐): Creature sprites in Assets (tests); no actor list
  - Saves (✗): No v1.04 save to read; the save view reads v1.07

## Notes

- Note: The CD generates cities, wilderness and random dungeons. The v1.04 floppy release is an installer; since November 23 it also opens as an install without extracting, from ARENA.H1 or from Disk 1's image with the other seven images beside it, its records and maps read through the installer (in code and tests; not yet opened in the app). `archive extract ARENA.H1 -o <folder>` still writes the installed files.

Symbols: **✓** (Yes) works in the app; **◐** (Partial) works, with the gaps listed under the table; **✗** (No) not available; **CLI** the command line has it and the GUI does not yet; **?** (Unknown) not enough evidence yet to rate it, usually because it has not been tried on that build; **n/a** (N/A) the build has no such content; **⊘** (Unsupported) a release that is out of scope: no support is planned.

Columns: **Records**: record views, formatting and scripts; **Dialogue**: conversation trees, stepping and speakers; **Audio**: sound effects, voices and music; **Video**: movies; **Mesh**: model previews, thumbnails and animation; **World**: 2D and 3D maps; **NPC construction**: everything that decides how an NPC or creature looks: race, FaceGen, head parts, hair, body, equipment and tints; sprites in the classic games; **Saves**: saved games.
