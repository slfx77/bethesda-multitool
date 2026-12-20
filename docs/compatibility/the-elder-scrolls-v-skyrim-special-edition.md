<!-- Generated from the matrix data; edit the data and re-render, not this page. -->

# The Elder Scrolls V: Skyrim Special Edition

Verified as of 2026-12-15. [All games](README.md) · [Back to the README](../../README.md#game-support)

| Release | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| ------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC      | ◐       | ◐        | ◐     | ◐     | ◐    | ◐     | ◐                | ◐     |

- **PC:** Steam (2026-8-31 update).
  - Records (◐): Special Edition seen in the app; not yet accepted
  - Dialogue (◐): Stored line order seen; lip sync in tests
  - Audio (◐): Voices, effects and music play in Assets (tests); not yet heard
  - Video (◐): 1080p logo Bink decodes, with sound (tests)
  - Mesh (◐): Model Tools; Assets preview tested; no hkx in Assets
  - World (◐): Tamriel seen in 2D and 3D after the armor model-path fix
  - NPC construction (◐): People and creatures from their records; not yet seen in the app
  - Saves (◐): Explore: header, character, plugins; CLI also face, items, values, perks, quests

**Out of scope** (no support is planned):

- **Xbox One:** Released 2016-10-28; Anniversary Edition 2021-11-11.
- **PS4:** Released 2016-10-28; Skyrim VR (PS VR) 2017-11-17; Anniversary Edition 2021-11-11.
- **Nintendo Switch:** Released 2017-11-17; Anniversary Edition 2022-9-29.
- **Xbox Series X|S (Anniversary Edition):** Anniversary Edition and the free next-generation update, released 2021-11-11.
- **PS5 (Anniversary Edition):** Anniversary Edition and the free next-generation update, released 2021-11-11.
- **Nintendo Switch 2 (Anniversary Edition):** Anniversary Edition, released 2025-12-9.

## Notes

- Note: The Anniversary Edition releases are listed here, under the Special Edition they extend. On PC the Anniversary Edition is a paid upgrade (released 2021-11-11) that no build here holds: the PC row is the Special Edition with only the four Creation Club files that the 2021 update gave all Special Edition players, so the upgrade's added content is untested. The PS4 row also covers Skyrim VR, its PS VR release.
- Note: Records use the same reader as the original release; one Special Edition quest, DA15Return, was seen in the app on November 20, read as on the original. Papyrus scripts can be read in the Archive Browser (View Papyrus on a .pex file) and, since November 29, from the Records panel, whose script and fragment rows open the decompiled script (seen in the app on Skyrim on November 30).
- Note: PC quest-log check: Bethesda `268f3509` on Shared `3a54ec79` and Bethesda `c47d6014` on Shared `010a88c0` both showed the original English log text for all three entries of **Unbound** through the CLI. The native `268f3509` Records replay found FormID `0003372B` and showed all three original entries at stages 150, 180 and 900. Bethesda `633947000` on Shared `23cf1564` showed the full Skyrim Special Edition title and PC badge on the original installation. The original PC edition showed the base Skyrim title with its own PC badge. The redesigned Records page found **Unbound** by FormID and exposed the original English text at all three stages. Native evidence.

Symbols: **✓** (Yes) works in the app; **◐** (Partial) works, with the gaps listed under the table; **✗** (No) not available; **CLI** the command line has it and the GUI does not yet; **?** (Unknown) not enough evidence yet to rate it, usually because it has not been tried on that build; **n/a** (N/A) the build has no such content; **⊘** (Unsupported) a release that is out of scope: no support is planned.

Columns: **Records**: record views, formatting and scripts; **Dialogue**: conversation trees, stepping and speakers; **Audio**: sound effects, voices and music; **Video**: movies; **Mesh**: model previews, thumbnails and animation; **World**: 2D and 3D maps; **NPC construction**: everything that decides how an NPC or creature looks: race, FaceGen, head parts, hair, body, equipment and tints; sprites in the classic games; **Saves**: saved games.
