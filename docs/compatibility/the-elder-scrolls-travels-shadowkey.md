<!-- Generated from the matrix data; edit the data and re-render, not this page. -->

# The Elder Scrolls Travels: Shadowkey

Verified as of 2026-12-15. [All games](README.md) · [Back to the README](../../README.md#game-support)

| Release | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| ------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| N-Gage  | ◐       | ◐        | ◐     | n/a   | ◐    | ◐     | ◐                | ◐     |

- **N-Gage:** N-Gage 2004-10-27 (open `system\apps\6r51`).
  - Records (◐): 16,562 records: scripts, strings, menus, entities, products, sounds
  - Dialogue (◐): Menu scripts as conversations; no speakers (tests)
  - Audio (◐): Effects and Ogg music in Assets; audio decode writes WAV
  - Video (n/a): Ships no movie files
  - Mesh (◐): Packed models preview with timed clips and still frames
  - World (◐): 21 zones; Azra seen in the 2D map and interactive 3D viewer
  - NPC construction (◐): Creature and merchant models preview through the pack catalog
  - Saves (◐): Read-only character and zone reader verified with game-writer fixtures

## Notes

- Note: Bethesda `90e2f7ffd` on Shared `87b2c796` matched the original metadata for all six N-Gage music tracks on Windows and Ubuntu. All six 8 kHz mono PCM16 WAVs were byte-identical across platforms and matched direct FFmpeg output on each operating system. Native audio playback and comparison with the N-Gage device remain open.
- Note: The final Ubuntu alpha archive on Bethesda `b2dde067` and Shared `654c9446` exported textured floor plans for all 21 original zones. All 21 PNGs matched the earlier Ubuntu build byte for byte. Azra's 1141 × 1141 image also matched the earlier Windows export. For whole-zone GLB, Azra exported with `--light none`. Default Azra and both tested Crypt 1 lighting modes reached the four-MiB metadata reservation before writing a GLB. A live N-Gage comparison still requires the matching device ROM and Z-drive dump. Candidate fb0cac82 on Shared f9fdf4b6 exported Azra and Crypt 1 with default lighting and unlit on Windows and Ubuntu. Every file stayed within the 4 MiB metadata limit. All 21 floor plans matched the released RGBA pixels on both platforms. The exact Windows package `92036b4a` on Shared `009448eb` reproduced all four prior Windows GLBs and all 21 released floor-plan PNGs byte for byte. Exact combined export replay.
- Note: Post-alpha Dialogue follows local callbacks and shows guarded pages and stored actions. The original Almathea reward and assignment branches passed in the portable suite and Windows viewer. Cross-script transitions remain source statements. The owner rating is pending.
- Note: December 19 combined CLI qualification. Bethesda `e8ebf0e59` on Shared `4e1c34e1` matched the retained pixels for all 21 original Shadowkey floor plans on Windows and Ubuntu. The Azra and Crypt 1 GLBs matched across platforms in default and unlit modes for geometry buffers and all 1,537 decoded embedded images. The largest GLB metadata block was 1,789,429 bytes. The live N-Gage comparison remains open.
- Note: Bethesda `cfb5c76af` on Shared `3bae9a61` passed 182 focused tests and the Windows build. In the Sandbox, the original rat model at slot 18 used skin index 3 and sequence `seq00`. Its native offscreen capture at 2.245614 seconds differed from the clip start and matched still frame 10 pixel for pixel. The package and source files retained their hashes. Bethesda `633947000` on Shared `23cf1564` passed 24 focused tests and the Windows build. Explore Assets played the original rat model from Shadowkey pack slot 18 in Sandbox. The native `seq00` transport advanced, paused, sought to 40 percent, stopped at the clip end with Loop off and wrapped with Loop on. The app exited normally. Exact interactive playback. The live N-Gage comparison remains open.
- Note: Bethesda `15ff53769` on Shared `23cf1564` reproduced all four retained Azra and Crypt 1 GLBs (default and unlit) byte for byte with the exact Windows CLI. The same Windows CLI reproduced all 21 original floor-plan PNGs byte for byte. All 1,919 original game files matched their recorded hashes before and after the run.
- Note: Bethesda `c5b0a1b59` on Shared `23cf1564` follows the retail Shadowkey script member boundaries. The original 1,535-script corpus has 4,245 retained methods and three game-refused roots. The CLI retains and prints the authored source for refused roots. The gate-2 map manifest passed all 169 checks and reproduced the 45 recorded expectations. Native Records remains unverified on this local revision.
- Note: Bethesda `90e2f7ffd` on Shared `87b2c796` reproduced all 21 original floor plans and four Azra and Crypt 1 GLBs on Windows and Ubuntu. All 6,940 geometry buffer views and the decoded pixels for all 1,537 image entries matched. The largest GLB metadata block was 1,789,429 bytes. The two game-writer save fixtures also matched their earlier transcripts. The live N-Gage comparison and a played retail save still need qualification.
- Note: The actual frozen Bethesda `593bae02` Windows and Linux delivery CLIs on Shared `1a117866` replayed all 21 original Shadowkey floor plans and four Azra and Crypt 1 scenes in 52 commands. All decoded pixels and all 6,940 geometry buffer views and 1,537 image entries matched across operating systems and against the earlier export. The original device scene comparison and native workflow remain open.

Symbols: **✓** (Yes) works in the app; **◐** (Partial) works, with the gaps listed under the table; **✗** (No) not available; **CLI** the command line has it and the GUI does not yet; **?** (Unknown) not enough evidence yet to rate it, usually because it has not been tried on that build; **n/a** (N/A) the build has no such content; **⊘** (Unsupported) a release that is out of scope: no support is planned.

Columns: **Records**: record views, formatting and scripts; **Dialogue**: conversation trees, stepping and speakers; **Audio**: sound effects, voices and music; **Video**: movies; **Mesh**: model previews, thumbnails and animation; **World**: 2D and 3D maps; **NPC construction**: everything that decides how an NPC or creature looks: race, FaceGen, head parts, hair, body, equipment and tints; sprites in the classic games; **Saves**: saved games.
