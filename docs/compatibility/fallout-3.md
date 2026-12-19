<!-- Generated from the matrix data; edit the data and re-render, not this page. -->

# Fallout 3

Verified as of 2026-12-15. [All games](README.md) · [Back to the README](../../README.md#game-support)

| Release  | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| -------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC       | ✓       | ✓        | ◐     | ◐     | ✓    | ◐     | ◐                | ?     |
| Xbox 360 | ✓       | ✓        | ◐     | ◐     | ✓    | ◐     | ◐                | ?     |

- **PC:** Steam (2026-2-15 update; the Game of the Year Edition too); PC DVD 2008-9-26 (open `Game\Data`).
  - Records (✓): Browsable: quests, scripts, links; presentation needs polish
  - Dialogue (✓): Full tree, voice
  - Audio (◐): Original PC Ogg voice plays with FFmpeg
  - Video (◐): 35 and 32 Bink movies decode, with sound (tests)
  - Mesh (✓): Previews, thumbnails, KF animation
  - World (◐): Full world with actors; sky open
  - NPC construction (◐): FaceGen, gear, alternate textures, thumbnails
  - Saves (?): Untested; reader built on New Vegas saves
- **Xbox 360:** Xbox 360 2008-8-22.
  - Records (✓): Browsable like PC: quests, scripts, links
  - Dialogue (✓): Every INFO one record, lines seen
  - Audio (◐): XMA sounds play in Assets; voices decode, box waits
  - Video (◐): 32 Bink movies decode, with sound (tests)
  - Mesh (✓): Previews, thumbnails, animation; two models seen
  - World (◐): Wasteland seen, drawn and lit as PC; sky open
  - NPC construction (◐): Textured Lucas Simms GLB from the original Xbox 360 build
  - Saves (?): STFS saves read; Fallout 3 never tried

**Out of scope** (no support is planned):

- **PS3:** No build available to test.

## Notes

- Note: Records are Yes on PC since November 23 and on Xbox 360 since November 24: quests with their stage result scripts, conditions and objective targets, script records and links can be browsed, and the presentation still needs polish (terminal menu items show raw program text, and some record kinds fall back to a plain field list); terminal result scripts are in Explore > Data > Reports. On PC the NPC construction cell is Partial until it is accepted in the app; since November 16 the actor preview plays the idle its standing pose comes from, the root held, and armor alternate textures apply (neither yet looked at in the app). The PC DVD had one record opened in the app and is otherwise untested; it uses the same formats as the Steam release. The Xbox 360 release was opened in Explore > Assets and, on December 1, in Explore > Maps, whose Wasteland drew and was lit as on PC (its World cell is Partial, with the PC's gaps); its NPC construction and Saves cells are not rated yet.
- Note: PC terminal workflow: Bethesda `268f3509` on Shared `3a54ec79` opened the original Citadel Information Terminal by editor ID and followed **Enclave Tactical Assessment** to the `CitadelTerminal1` note. Back restored the selected terminal page, and Forward reopened the same note.

Symbols: **✓** (Yes) works in the app; **◐** (Partial) works, with the gaps listed under the table; **✗** (No) not available; **CLI** the command line has it and the GUI does not yet; **?** (Unknown) not enough evidence yet to rate it, usually because it has not been tried on that build; **n/a** (N/A) the build has no such content; **⊘** (Unsupported) a release that is out of scope: no support is planned.

Columns: **Records**: record views, formatting and scripts; **Dialogue**: conversation trees, stepping and speakers; **Audio**: sound effects, voices and music; **Video**: movies; **Mesh**: model previews, thumbnails and animation; **World**: 2D and 3D maps; **NPC construction**: everything that decides how an NPC or creature looks: race, FaceGen, head parts, hair, body, equipment and tints; sprites in the classic games; **Saves**: saved games.
