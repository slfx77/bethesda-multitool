<!-- Generated from the matrix data; edit the data and re-render, not this page. -->

# Fallout 4

Verified as of 2026-12-15. [All games](README.md) · [Back to the README](../../README.md#game-support)

| Release | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| ------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC      | ✅      | ⭕       | ⭕    | ⭕    | ⭕   | ⭕    | ⭕               | ⭕    |

- **PC:** Steam install.
  - Records (✅): Views, log text, Papyrus and own names seen
  - Dialogue (⭕): Topics and responses by quest; no choice tree
  - Audio (⭕): All sounds offered; sample decodes (tests)
  - Video (⭕): 14 Bink 2 movies play, 13 with sound (tests)
  - Mesh (⭕): Models preview textured in Assets (BA2); no Havok
  - World (⭕): World draws; gaps in materials, collision, speed
  - NPC construction (⭕): Original Piper placed and posed in an offscreen capture; BA2 archives found automatically
  - Saves (⭕): Explore: header, character, plugins; CLI also face, items, values, perks, quests

**Out of scope** (no support is planned):

- **Xbox One:** Released 2015-11-10; Anniversary Edition 2025-11-10.
- **PS4:** Released 2015-11-10; Anniversary Edition 2025-11-10.
- **Xbox Series X|S:** Next-generation update, released 2024-4-25; Anniversary Edition 2025-11-10.
- **PS5:** Next-generation update, released 2024-4-25; Anniversary Edition 2025-11-10.
- **Nintendo Switch 2 (Anniversary Edition):** Anniversary Edition, released 2026-2-24.

## Notes

- Note: Fallout 4 was never released on the original Nintendo Switch (as of December 3, 2026).
- Note: Since November 16 responses take their topic's quest, so the Quest picker is expected to show each topic's lines (not yet looked at in the app). Papyrus scripts can be read in the Archive Browser (View Papyrus on a .pex file) and, since November 29, from the Records panel, whose script and fragment rows open the decompiled script (seen in the app on Skyrim on November 30 and on Fallout 4 on December 2).
- Note: PCM WAV effects played. Bethesda `268f3509` on Shared `3a54ec79` decoded and exported an original XWM effect and original FUZ voices from the base game and Automatron. The base voice exported its original LIP bytes. In native Assets, the XWM effect played, paused and sought to 0:18, and the Automatron voice played to its end. On the same pin, the original `MUS_Discover_City_01.xwm` and `MUS_Combat_01.xwm` decoded and exported through Assets and the CLI. All PCM matched direct FFmpeg decoding. Bethesda `92036b4a` on Shared `009448eb` verified Play, Pause, Seek and Resume in native Assets for both original cues. The same exact build decoded and exported both archive members with matching PCM. Listening quality awaits owner review. Native music and PCM receipts.

Symbols: **✅** (Yes) works in the app; **⭕** (Partial) works, with the gaps listed under the table; **❌** (No) not available; **CLI** the command line has it and the GUI does not yet; **?** (Unknown) not enough evidence yet to rate it, usually because it has not been tried on that build; **n/a** (N/A) the build has no such content; **⊘** (Unsupported) a release that is out of scope: no support is planned.

Columns: **Records**: record views, formatting and scripts; **Dialogue**: conversation trees, stepping and speakers; **Audio**: sound effects, voices and music; **Video**: movies; **Mesh**: model previews, thumbnails and animation; **World**: 2D and 3D maps; **NPC construction**: everything that decides how an NPC or creature looks: race, FaceGen, head parts, hair, body, equipment and tints; sprites in the classic games; **Saves**: saved games.
