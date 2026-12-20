<!-- Generated from the matrix data; edit the data and re-render, not this page. -->

# An Elder Scrolls Legend: Battlespire

Verified as of 2026-12-15. [All games](README.md) · [Back to the README](../../README.md#game-support)

| Release | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| ------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC      | ✓       | ✓        | ◐     | ◐     | ✓    | ✓     | ◐                | ◐     |

- **PC:** Steam (2026-8-31 update); CD 1997-11-13 (open `batspire`).
  - Records (✓): Labeled views with links; talk rows as the game reads them
  - Dialogue (✓): Dialogue tab steps talk tables as GAME.EXE does
  - Audio (◐): Talk voices, effects and music play
  - Video (◐): All six CD-root movies play and seek
  - Mesh (✓): Textured previews; thumbnails in view all drawn
  - World (✓): 48 lit, hazed levels, sky and water
  - NPC construction (◐): BSI art in Assets (tests); no actor list
  - Saves (◐): Saves read in CLI and Explore: player, level, variables, picture (tests)

## Notes

- Note: The Mesh rating comes from the Steam release. The CD ships the same model and texture archives, an unpatched level archive and no loose deathmatch levels. Bethesda 633947000 on Shared 23cf1564 verified native play, pause and seek for all six original CD-root movies and exited normally. All six stored RGB frame samples and all five audio tracks matched independent FFmpeg decodes. Listening and the owner verdict remain open. Exact six-movie replay. The same build verified native playback, waveform seeking and reset on all seven original CD WAVs and all seven Steam Ogg tracks. The Windows Sandbox used FFmpeg 9.1 in the app process for Steam. All extracted CD WAVs matched their retained references. Audio listening and owner review remain open. Exact music replay.

Symbols: **✓** (Yes) works in the app; **◐** (Partial) works, with the gaps listed under the table; **✗** (No) not available; **CLI** the command line has it and the GUI does not yet; **?** (Unknown) not enough evidence yet to rate it, usually because it has not been tried on that build; **n/a** (N/A) the build has no such content; **⊘** (Unsupported) a release that is out of scope: no support is planned.

Columns: **Records**: record views, formatting and scripts; **Dialogue**: conversation trees, stepping and speakers; **Audio**: sound effects, voices and music; **Video**: movies; **Mesh**: model previews, thumbnails and animation; **World**: 2D and 3D maps; **NPC construction**: everything that decides how an NPC or creature looks: race, FaceGen, head parts, hair, body, equipment and tints; sprites in the classic games; **Saves**: saved games.
