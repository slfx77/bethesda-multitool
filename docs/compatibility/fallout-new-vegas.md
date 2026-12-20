<!-- Generated from the matrix data; edit the data and re-render, not this page. -->

# Fallout: New Vegas

Verified as of 2026-12-15. [All games](README.md) · [Back to the README](../../README.md#game-support)

| Release                      | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| ---------------------------- | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC                           | ✓       | ◐        | ◐     | ◐     | ✓    | ✓     | ◐                | ◐     |
| Xbox 360                     | ✓       | ✓        | ◐     | ◐     | ✓    | ✓     | ◐                | ◐     |
| PS3                          | ✓       | ✓        | ◐     | ◐     | ◐    | ◐     | ◐                | ?     |
| Xbox 360 (leaked prototypes) | n/a     | n/a      | ◐     | n/a   | n/a  | n/a   | n/a              | n/a   |
| Xbox 360 (memory dumps)      | ✓       | ✓        | ◐     | n/a   | ◐    | ◐     | ◐                | n/a   |

- **PC:** Steam (2022-5-24 update); Steam retail DVD 2010-9-16.
  - Records (✓): Browsable: quests, scripts, links; presentation needs polish
  - Dialogue (◐): Full tree, voice
  - Audio (◐): Original retail Ogg voice plays with FFmpeg
  - Video (◐): One Bink intro decodes, with sound (tests)
  - Mesh (✓): Previews, thumbnails, KF animation
  - World (✓): Full world with actors, water, sky, walk
  - NPC construction (◐): FaceGen, gear, alternate textures, thumbnails
  - Saves (◐): Played .fos opens in Explore with a Fallout save Overview
- **Xbox 360:** Xbox 360 final 2010-8-22; prototypes 2010-7-21, 2010-8-22, 2011-2-15.
  - Records (✓): Browsable like PC; three prototypes opened
  - Dialogue (✓): Split lines merged, seen; XMA silent
  - Audio (◐): XMA plays in Assets; voices via the Transcriber
  - Video (◐): Final and prototype Bink movies decode, with sound (tests)
  - Mesh (✓): Preview, thumbnail, animation; one model seen
  - World (✓): As PC; small DDX texture losses
  - NPC construction (◐): As PC; final build not tested in GUI
  - Saves (◐): Eight prototype saves read whole (tests); one opened in Explore
- **PS3:** PS3 2010-9-5 (open `PS3_GAME\USRDIR\DATA`).
  - Records (✓): Browsable like PC: quests, conditions, links
  - Dialogue (✓): Xbox 360 layout; lines seen
  - Audio (◐): All sounds reach the player (tests); unheard
  - Video (◐): Bink intro decodes, with sound (tests)
  - Mesh (◐): Models, KF seen; PS3 textures not yet judged
  - World (◐): Mojave opens in 2D by default and carries into 3D
  - NPC construction (◐): Textured Boone GLB with the original PS3 FaceGen archive
  - Saves (?): PS3 save folders not read; none to test
- **Xbox 360 (leaked prototypes):** Xbox 360 prototype 2010-4-17; undated textures-only prototype.
  - Records (n/a): No plugin
  - Dialogue (n/a): No plugin
  - Audio (◐): All 19,795 XMA offered, samples decode (tests)
  - Video (n/a): Data-only leaks; no movie files
  - Mesh (n/a): No meshes; DDX texture thumbnails only
  - World (n/a): No master or meshes
  - NPC construction (n/a): No master or meshes
  - Saves (n/a): No executable, so no saves
- **Xbox 360 (memory dumps):** Xbox 360 memory dumps (not a game build).
  - Records (✓): Labeled records, links, rebuilt scripts; one dump seen
  - Dialogue (✓): Resident forms only; provenance view not yet seen
  - Audio (◐): Assets plays 1,844 of 3,437 XMA (tests)
  - Video (n/a): Memory images; movies stream, not resident
  - Mesh (◐): Explore previews carved NIFs and reconstructed runtime meshes. A NIF can use textures supplied by the Load Order. Runtime meshes without material paths display as geometry.
  - World (◐): Captured cells over master terrain (cells tested); no actors
  - NPC construction (◐): Runtime NPCs; worn gear CLI only
  - Saves (n/a): Dumps hold the exe's save tag only

## Notes

- Note: Xbox 360 memory dumps. Explore → Assets opens on **Recovered**. With **Include subfolders** on, the gallery and its search cover the entire capture. Select **Load Order** to browse the supplementary builds. Their textures are available to recovered models in either view. Partial files are labeled. For a recovered asset with a known byte offset, View Offset in File opens the original memory dump in Hex at that byte. Hex’s Go to offset moves within the file already open there. Hex paging, Go to offset and byte search passed on Bethesda `53be339af` with Shared `23cf1564` at 960 × 900 (96 DPI). The recovered DDX from the original New Vegas beta dump opened at byte `0x010BA1B6`. With Filters open at that width, the trailing hex bytes were clipped on screen. The accessibility tree matched all 16 bytes. The local follow-up `21d255ea7` adds horizontal panning for the address, hex and ASCII columns at 960 × 900 with Filters open. The original dump replay exposed all 16 bytes by panning and retained the source jump, mouse-wheel row movement, paging, file-relative offset and byte search. At 1280 × 900 (96 DPI), the matching Preview and context menu commands were absent for a loose retail DDS and for the same DDS inside the original Mercenary Pack BSA. The owner’s hands-on Xbox 360-to-PC asset conversion check covers Fallout: New Vegas.
- Note: Records are Yes on PC, Xbox 360 and PS3 since November 23: quests with their stage result scripts, conditions and objective targets, script records and links can be browsed, and the presentation still needs polish (terminal menu items show raw program text, and some record kinds fall back to a plain field list); terminal result scripts are in Explore > Data > Reports. The memory dumps' records are Yes since November 24: what a dump shows depends on what it captured, its scripts are the app's rebuild from compiled code, and its quest stages show no text or result script. The NPC construction cells of PC, Xbox 360 and the memory dumps are Partial until they are accepted in the app; since November 16 the actor preview plays the idle its standing pose comes from, the root held, and armor alternate textures apply (neither yet looked at in the app). The Steam retail DVD had one record opened in the app and is otherwise untested; it uses the same formats as the Steam release. Bethesda `5daba90bc` reports Big-endian for the original PS3 master and Little-endian for the Steam master. Each statistics report matched its predecessor apart from the byte-order label.
- Note: PC Assets on exact Bethesda `92036b4a` and Shared `009448eb` kept folders as navigation chips and listed only files in Gallery and Details. Include subfolders added the original loose DDS and all five original Mercenary Pack BSA files in their respective scopes. One click opened each tested folder or archive chip, and Up restored Pack. Tab and Space checked the original DDS without selecting a Preview. The check remained visible away from focus and stayed selected in Gallery and Details. Exact keyboard replay. Toggling recursion in Pack Details left both Type values 74 px left of their header at 1450 px. The offset persisted at 1280 px and cleared at 960 px without leaving Pack. Settled alignment replay. Exact file-only Assets workflow. Bethesda `8e33b00ee` on Shared `23cf1564` opened the original MercenaryPack.bsa by passing only the archive path to the Windows app in Sandbox. Explore Assets showed the archive path and textures folder. The `--file` control reached the same view. Both app launches exited normally, and all 17 launcher tests passed. Exact startup replay.
- Note: PC terminal workflow: Bethesda `268f3509` on Shared `3a54ec79` found `HVTurretTargetingAllowedTerminal` in Layouts. The Hidden Valley menu displayed both authored choices. View in Records opened the terminal, and expanding Menu Items exposed the first choice’s stored `SetEnemy` result script. On `268f3509`, raw CLR collection names appeared beside the script and original `HonestHearts.esm` remained after Apply and reopening. On exact Bethesda `92036b4a` and Shared `009448eb`, Records displayed result text, script provenance and authored code in separate rows. Load Order retained original `HonestHearts.esm` after removing and re-adding it in English and Pseudo. Exact terminal and Load Order replay.
- Note: PC Maps qualification, December 19. The isolated Windows build with the `d457ce287` map patch on Shared `ec40f6e5` opened the original Steam master on the Strip. Rendered models enabled when the renderer became ready, drew placed geometry and the app exited normally. The WastelandNV profiler replay with the 128-mesh upload cap applied 163 overlay passes. The overlay stayed visible once models appeared. The run reached its 330-second cutoff while textures were still loading. Whole-world overlay convergence remains open. Bethesda `dd2512ea6` on Shared `23cf1564` ran a direct 1× orthographic REPCONN export from the original Steam master in Sandbox. All nine tiles fully settled before readback and matched the previous capture byte for byte. Both Lake Mead runs used the original water cell and each wrote four fully settled tiles. The requested noon and night runs produced the same bytes because the profiler left the viewer clock at its default. Bethesda `15ff53769` on Shared `23cf1564` applied the requested export hour in the same original Lake Mead scene. At noon and 2 a.m., all four tiles fully settled at each hour and the live planar reflection stayed unbound. In the same open-water sample, average 8-bit luminance was 69.12 at noon and 4.97 at night.

Symbols: **✓** (Yes) works in the app; **◐** (Partial) works, with the gaps listed under the table; **✗** (No) not available; **CLI** the command line has it and the GUI does not yet; **?** (Unknown) not enough evidence yet to rate it, usually because it has not been tried on that build; **n/a** (N/A) the build has no such content; **⊘** (Unsupported) a release that is out of scope: no support is planned.

Columns: **Records**: record views, formatting and scripts; **Dialogue**: conversation trees, stepping and speakers; **Audio**: sound effects, voices and music; **Video**: movies; **Mesh**: model previews, thumbnails and animation; **World**: 2D and 3D maps; **NPC construction**: everything that decides how an NPC or creature looks: race, FaceGen, head parts, hair, body, equipment and tints; sprites in the classic games; **Saves**: saved games.
