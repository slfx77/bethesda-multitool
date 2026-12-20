<!-- Generated from the matrix data; edit the data and re-render, not this page. -->

# The Elder Scrolls IV: Oblivion Remastered

Verified as of 2026-12-15. [All games](README.md) · [Back to the README](../../README.md#game-support)

| Release | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| ------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC      | ✓       | ✓        | ◐     | ◐     | ✓    | ✓     | ✓                | ◐     |

- **PC:** Steam install (open `Content\Dev\ObvData\Data`, pick Oblivion.esm).
  - Records (✓): Original Oblivion.esm; remaster plugins not applied
  - Dialogue (✓): Original dialogue; remaster plugins not applied
  - Audio (◐): Data sounds reach the player (tests); Unreal unread
  - Video (◐): 25 movies play: 24 Bink 2 and one MP4 (tests)
  - Mesh (✓): Original models; Unreal Engine assets unread
  - World (✓): Original world data; Unreal Engine content unread
  - NPC construction (✓): Original data: actors drawn; Unreal Engine characters unread
  - Saves (◐): Open a Remastered .sav in Explore Records or decode it in the CLI

**Out of scope** (no support is planned):

- **Xbox Series X|S:** Released 2025-4-22.
- **PS5:** Released 2025-4-22.
- **Nintendo Switch 2:** Released 2026-8-11.

## Notes

- Note: Oblivion Remastered was never released on Xbox One, PS4 or the original Nintendo Switch (as of December 3, 2026).
- Note: The PC row covers only the original Oblivion data inside the remaster (`ObvData\Data`), which matches the Steam release apart from its larger, re-encoded voice archives: its Records and World cells are Yes for that data since November 23, and its Mesh, NPC construction and Dialogue cells since November 24. The remaster's own Unreal Engine 5 models, textures and characters are not read, and its added plugins are not applied when Oblivion.esm is opened alone.

Symbols: **✓** (Yes) works in the app; **◐** (Partial) works, with the gaps listed under the table; **✗** (No) not available; **CLI** the command line has it and the GUI does not yet; **?** (Unknown) not enough evidence yet to rate it, usually because it has not been tried on that build; **n/a** (N/A) the build has no such content; **⊘** (Unsupported) a release that is out of scope: no support is planned.

Columns: **Records**: record views, formatting and scripts; **Dialogue**: conversation trees, stepping and speakers; **Audio**: sound effects, voices and music; **Video**: movies; **Mesh**: model previews, thumbnails and animation; **World**: 2D and 3D maps; **NPC construction**: everything that decides how an NPC or creature looks: race, FaceGen, head parts, hair, body, equipment and tints; sprites in the classic games; **Saves**: saved games.
