<!-- Generated from the matrix data; edit the data and re-render, not this page. -->

# The Elder Scrolls Travels: Stormhold

Verified as of 2026-12-15. [All games](README.md) · [Back to the README](../../README.md#game-support)

| Release | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| ------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| J2ME    | ◐       | ◐        | n/a   | n/a   | ◐    | ◐     | ◐                | ◐     |

- **J2ME:** Final J2ME release (the JAR or its unpacked folder).
  - Records (◐): 440 records; columns named from the game's code
  - Dialogue (◐): NPC strings as flat groups
  - Audio (n/a): Ships no sounds and no audio code
  - Video (n/a): Ships no movie files
  - Mesh (◐): GLB and Blender export from Explore > Maps
  - World (◐): Floor plans, 3D, Game lens, fog, objects, and keyboard crossing in Original Art
  - NPC construction (◐): 41 monsters, 6 camp people; the game's figures
  - Saves (◐): FreeJ2ME-Plus saves open in Explore's file picker and the CLI

## Notes

- Note: The frozen run51 assembled Windows CLI and a fresh extraction of its Linux delivery tar at Bethesda `593bae02` on Shared `1a117866` reproduced all 364 Stormhold Save section lines. All 147 Linux publish hashes matched the delivered archive and extracted files. The original save and JAR retained their recorded hashes.
- Note: Bethesda `f3194d2a0` on Shared `23cf1564` opened the original `es_gamestate5548` index through Explore > Open file. Records showed one Saved games row and restored the same save after a round trip through Dawnstar. The exact Windows CLI reproduced all 364 decoded lines. Original native save replay. Bethesda `53be339af` on the same Shared pin showed the correct game title and J2ME badge on the original save and JAR. Native J2ME source replay.

Symbols: **✓** (Yes) works in the app; **◐** (Partial) works, with the gaps listed under the table; **✗** (No) not available; **CLI** the command line has it and the GUI does not yet; **?** (Unknown) not enough evidence yet to rate it, usually because it has not been tried on that build; **n/a** (N/A) the build has no such content; **⊘** (Unsupported) a release that is out of scope: no support is planned.

Columns: **Records**: record views, formatting and scripts; **Dialogue**: conversation trees, stepping and speakers; **Audio**: sound effects, voices and music; **Video**: movies; **Mesh**: model previews, thumbnails and animation; **World**: 2D and 3D maps; **NPC construction**: everything that decides how an NPC or creature looks: race, FaceGen, head parts, hair, body, equipment and tints; sprites in the classic games; **Saves**: saved games.
