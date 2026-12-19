<!-- Generated from the matrix data; edit the data and re-render, not this page. -->

# The Elder Scrolls V: Skyrim (Legendary Edition)

Verified as of 2026-12-15. [All games](README.md) · [Back to the README](../../README.md#game-support)

| Release  | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| -------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC       | ✓       | ◐        | ◐     | ◐     | ◐    | ◐     | ◐                | ◐     |
| Xbox 360 | ✓       | ◐        | ◐     | ◐     | ◐    | ◐     | ◐                | ✗     |

- **PC:** Original release on Steam (2026-6-16 update) with Dawnguard, Hearthfire and Dragonborn; Steam retail disc 2011-10-6.
  - Records (✓): Skyrim's own views, log text and Papyrus
  - Dialogue (◐): Story order seen; voice playback not yet seen
  - Audio (◐): Voices, effects and music play in Assets (tests)
  - Video (◐): Logo Bink decodes, with sound (tests)
  - Mesh (◐): Models preview textured in Assets; seen, not yet accepted
  - World (◐): Full world; no NPCs drawn
  - NPC construction (◐): Actors posed and dressed; checked in the app
  - Saves (◐): Explore: header, character, plugins; CLI also face, items, values, perks, quests
- **Xbox 360:** Xbox 360 2011-9-27 (open the extracted `Data` folder).
  - Records (✓): Split INFO merged; Skyrim's views, log text seen
  - Dialogue (◐): Split responses merged (code); speaker lines not yet seen
  - Audio (◐): Music and voice seen in Assets; effects tested
  - Video (◐): Logo Bink decodes, with sound (tests)
  - Mesh (◐): Packed models and DDX textures convert; seen in Assets
  - World (◐): Tamriel seen in 2D and 3D, land textured; objects not seen close
  - NPC construction (◐): People composed and posed as on PC; not seen in the app
  - Saves (✗): No Skyrim save reader

**Out of scope** (no support is planned):

- **PS3:** No build available to test.

## Notes

- Note: This table covers the original release: the PC row's Steam build holds its three add-ons, Dawnguard, Hearthfire and Dragonborn, while the Steam retail disc and the Xbox 360 release hold Skyrim.esm alone.
- Note: Since October 27 the Quest picker shows each topic's responses under its quest. Papyrus scripts can be read in the Archive Browser (View Papyrus on a .pex file) and, since November 29, from the Records panel, whose script and fragment rows open the decompiled script (seen in the app on Skyrim on November 30).

Symbols: **✓** (Yes) works in the app; **◐** (Partial) works, with the gaps listed under the table; **✗** (No) not available; **CLI** the command line has it and the GUI does not yet; **?** (Unknown) not enough evidence yet to rate it, usually because it has not been tried on that build; **n/a** (N/A) the build has no such content; **⊘** (Unsupported) a release that is out of scope: no support is planned.

Columns: **Records**: record views, formatting and scripts; **Dialogue**: conversation trees, stepping and speakers; **Audio**: sound effects, voices and music; **Video**: movies; **Mesh**: model previews, thumbnails and animation; **World**: 2D and 3D maps; **NPC construction**: everything that decides how an NPC or creature looks: race, FaceGen, head parts, hair, body, equipment and tints; sprites in the classic games; **Saves**: saved games.
