<!-- Generated from the matrix data; edit the data and re-render, not this page. -->

# The Elder Scrolls Travels: Dawnstar

Verified as of 2026-12-15. [All games](README.md) · [Back to the README](../../README.md#game-support)

| Release | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| ------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| J2ME    | ◐       | ◐        | n/a   | n/a   | ◐    | ◐     | ◐                | ◐     |

- **J2ME:** Final J2ME release (the JAR or its unpacked folder).
  - Records (◐): 482 records; columns named from the game's code
  - Dialogue (◐): NPC strings as flat groups
  - Audio (n/a): Ships no sounds and no audio code
  - Video (n/a): Ships no movie files
  - Mesh (◐): GLB and Blender export from Explore > Maps
  - World (◐): Floor plans, 3D maps, Original Art, Game lens, fog, objects
  - NPC construction (◐): 42 monsters, 5 people, 4 champions; game's figures
  - Saves (◐): FreeJ2ME-Plus saves open in Explore's file picker and the CLI

## Notes

- Note: The frozen run51 assembled Windows CLI and a fresh extraction of its Linux delivery tar at Bethesda `593bae02` on Shared `1a117866` reproduced all 838 Dawnstar Save section lines. All 147 Linux publish hashes matched the delivered archive and extracted files. The original save and JAR retained their recorded hashes.
- Note: The delivered Windows and Ubuntu alpha CLIs on Bethesda `b2dde067` and Shared `654c9446` decoded the original Stormhold and Dawnstar saves. The complete 364-line Stormhold and 838-line Dawnstar transcripts matched across both platforms and matched the earlier `eb8610494` portable Windows run. The Windows donor `c47d6014` on Shared `010a88c0` also reproduced both complete alpha outputs after CRLF-to-LF normalization. The combined Windows package `92036b4a` on Shared `009448eb` also matched every decoded line from the original saves and preserved both original JAR and save hashes. Exact source and transcript digests.
- Note: December 19 combined CLI qualification. Bethesda `e8ebf0e59` on Shared `4e1c34e1` reproduced the retained Stormhold and Dawnstar save transcripts on Windows and Ubuntu. The full Stormhold transcript matched all 364 lines and the Dawnstar transcript matched all 838. The original stores and their matching JARs kept their recorded hashes.
- Note: Bethesda `f3194d2a0` on Shared `23cf1564` opened the original `es_gamestate2269` companion file after Stormhold. Records showed its backing index as one Saved games row. The first-run marker was rejected and the Dawnstar save stayed open. The exact Windows CLI reproduced all 838 decoded lines. Original native save replay. Bethesda `53be339af` on the same Shared pin showed the correct game title and J2ME badge on the original save and JAR. Native J2ME source replay.
- Note: Bethesda `90e2f7ffd` on Shared `87b2c796` reproduced the original Stormhold and Dawnstar save reports with the same portable package on Windows and Ubuntu. All 364 Stormhold and 838 Dawnstar lines in the Save sections matched the qualified transcripts.

Symbols: **✓** (Yes) works in the app; **◐** (Partial) works, with the gaps listed under the table; **✗** (No) not available; **CLI** the command line has it and the GUI does not yet; **?** (Unknown) not enough evidence yet to rate it, usually because it has not been tried on that build; **n/a** (N/A) the build has no such content; **⊘** (Unsupported) a release that is out of scope: no support is planned.

Columns: **Records**: record views, formatting and scripts; **Dialogue**: conversation trees, stepping and speakers; **Audio**: sound effects, voices and music; **Video**: movies; **Mesh**: model previews, thumbnails and animation; **World**: 2D and 3D maps; **NPC construction**: everything that decides how an NPC or creature looks: race, FaceGen, head parts, hair, body, equipment and tints; sprites in the classic games; **Saves**: saved games.
