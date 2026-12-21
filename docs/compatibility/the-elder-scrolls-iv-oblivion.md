<!-- Generated from the matrix data; edit the data and re-render, not this page. -->

# The Elder Scrolls IV: Oblivion

Verified as of 2026-12-15. [All games](README.md) · [Back to the README](../../README.md#game-support)

| Release                  | Records | Dialogue | Audio | Video | Mesh | World | NPC construction | Saves |
| ------------------------ | ------- | -------- | ----- | ----- | ---- | ----- | ---------------- | ----- |
| PC                       | ✓       | ◐        | ◐     | ◐     | ✓    | ✓     | ◐                | ?     |
| PC (install discs)       | ◐       | ◐        | ◐     | ◐     | ◐    | ◐     | ◐                | ?     |
| Xbox 360                 | ◐       | ◐        | ◐     | ◐     | ◐    | ✓     | ◐                | ✗     |
| J2ME (Travels)           | ◐       | ◐        | n/a   | n/a   | n/a  | ✓     | ◐                | ◐     |
| J2ME (Travels, China)    | ◐       | ◐        | ◐     | n/a   | n/a  | ✓     | ◐                | ◐     |
| PSP (Travels prototypes) | ◐       | ◐        | ◐     | ◐     | ◐    | ✓     | ✗                | CLI   |

- **PC:** Steam Game of the Year Edition with Knights of the Nine and Shivering Isles (2022-6-18 update).
  - Records (✓): 13 Oblivion views; other kinds as field lists
  - Dialogue (◐): Choices step; INFO result scripts read (code)
  - Audio (◐): Voice lines played; effects and music reach the player (tests)
  - Video (◐): 9 Bink movies decode, 4 with sound (tests)
  - Mesh (✓): Previews, thumbnails, moving flame, KF animation
  - World (✓): Full world; no NPCs, fire particles, LOD trees
  - NPC construction (◐): FaceGen, gear, thumbnails; wrist seam, colors unverified
  - Saves (?): Explore and CLI route tested with fixtures; no original save
- **PC (install discs):** PC DVD 2006-5-4; Game of the Year Edition 2007-8-21; Shivering Isles 2007-3-5; Knights of the Nine 2006-9-26.
  - Records (◐): Records seen on 2006 DVD. Four cabinet sets tested in place
  - Dialogue (◐): Dialogue seen on 2006 DVD. Four cabinet sets tested in place
  - Audio (◐): Disc sounds reach the player (tests); unheard
  - Video (◐): 18 cabinet Bink movies decode, with sound (tests)
  - Mesh (◐): Models previewed from four cabinet sets (tests)
  - World (◐): Land read in place from four cabinet sets (tests)
  - NPC construction (◐): Baurus or Haskill assembled in place from four cabinet sets (tests)
  - Saves (?): Explore and CLI route tested with fixtures; no original save
- **Xbox 360:** Xbox 360 2006-2-13.
  - Records (◐): As Steam; exterior cells in their worlds (code)
  - Dialogue (◐): Split responses and scripts merged (tests); not yet seen
  - Audio (◐): XMA effects and music play in Assets (tests); not looked at
  - Video (◐): 10 Bink movies decode, 5 with sound (tests)
  - Mesh (◐): Static models seen textured; skinned ones read (tests), not yet seen
  - World (✓): Worlds, terrain, land textures and static models drawn
  - NPC construction (◐): Textured static Baurus GLB seen; skinned bodies read since (tests)
  - Saves (✗): No Oblivion save reader (Fallout saves only)
- **J2ME (Travels):** 2006-7-14 (the JAR or its unpacked folder).
  - Records (◐): 1,261 records; scripts listed, every definition block named
  - Dialogue (◐): One record per conversation; speakers named
  - Audio (n/a): Ships no sounds and no audio code
  - Video (n/a): Ships no movie files
  - Mesh (n/a): 2D game; no 3D models
  - World (✓): 16 of 17 levels drawn (2D game)
  - NPC construction (◐): Templates drawn through their atlases; start actors on maps
  - Saves (◐): Original played save opens in Explore Records
- **J2ME (Travels, China):** 2007-9-10; 2007-9-20 (the JAR or its unpacked folder).
  - Records (◐): 1,307 (Sep 10) and 1,261 (Sep 20) records; every definition block named
  - Dialogue (◐): One record per conversation; speakers named
  - Audio (◐): WAV effects play; MIDI prepares an Assets preview
  - Video (n/a): Ships no movie files
  - Mesh (n/a): 2D game; no 3D models
  - World (✓): All 18 levels (Sep 10); 16 of 17 (Sep 20)
  - NPC construction (◐): Templates drawn through their atlases; start actors on maps
  - Saves (◐): Original September 10 save opens in Records
- **PSP (Travels prototypes):** 2007-1-31, 2007-2-1, 2007-1-11, 2006-11-21, 2006-6-9, 2007-4-27 (folder or UMD image).
  - Records (◐): Pack records and quests with actor, zone, template and model links
  - Dialogue (◐): Post-alpha viewer follows stored choices
  - Audio (◐): Music plays; effects and movie sound via audio decode
  - Video (◐): Four April 2007 Bink movies decode, 3 with sound (tests)
  - Mesh (◐): 56 to 510 models a build preview, textured (tests); zones export
  - World (✓): Every zone in 2D and 3D with pickable objects and linked spawner markers
  - NPC construction (✗): Template meshes preview; runtime NPC assembly unavailable
  - Saves (CLI): Memory Stick save metadata and plaintext profiles in CLI

**Out of scope** (no support is planned):

- **PS3:** No build available to test.

## Notes

- Note: The J2ME and PSP rows are The Elder Scrolls Travels: Oblivion, handheld games of their own that share the name (the PSP game was canceled; its prototypes are what exists), not ports of The Elder Scrolls IV. Bethesda `53be339af` on Shared `23cf1564` opened the original July 2006 English and September 2007 Chinese saves and JARs in native Explore. The title and J2ME badge matched on all four openings, and Records listed the playable save from each JAR. Native J2ME source replay.
- Note: The frozen run51 assembled Bethesda `593bae02` on Shared `1a117866` completed 214 original-data commands on the delivered Windows and Ubuntu CLIs. All 86 original J2ME map cases and 20 June 2006 PSP dictionary commands per platform passed. All 321 map PNG pairs and 648 PSP texture PNG pairs matched the original-data references and were byte-identical across the two delivery packages. The later portable and native results remain scoped to their recorded revisions.
- Note on The Elder Scrolls Travels: Oblivion (PSP prototypes): Windows `5e33e8ba6` on Shared `3bae9a61` rendered both Rhalta starts offscreen from the original January 31 and February 1 discs. Each zone produced identical camera, scene composition and PNGs across the two discs. Against January gameplay, median landmark error was 2.13 pixels in Zone 1 and 3.12 in Zone 2. On the exact combined `578db7fb` Windows package with Shared `d197d57a`, the January 31 and February 1 scene and thumbnail cameras matched the corrected Rhalta placement. June 9 kept its earlier prison and crypt camera positions. The packaged Dialogue Core matched all six original discs, including every DyingMan choice and response on the five populated discs and zero conversations on the June disc. In the Windows Sandbox, the same build opened the original January disc in Explore → Maps, listed 72 worlds, drew Anticlere_1 in 2D and exited normally. Interactive camera alignment, lighting and the Zone 2 entry transition remain open.
- Note: Dialogue steps through choices; since November 16 the Quest picker lists a shared topic under each of its quests (not yet looked at in the app). On Xbox 360 the World cell is Yes since December 2, when its 3D view drew a city's static models in the app; the other Xbox 360 cells are not yet checked in the app. For the 2006 DVD, each GOTY disc and the standalone Shivering Isles disc, open the folder holding the cabinet set, its data1.hdr or a numbered data cabinet. Each GOTY disc supplies its own Oblivion.esm. Disc 2 also lists Knights.esp and the Shivering Isles marker in Load Order. The standalone Knights of the Nine disc uses self-extracting installers that the app does not open.
- Note on The Elder Scrolls Travels: Oblivion (PSP prototypes): Records lists pack entries and text strings in all six prototypes. Five also contain conversations and quests. In the January 31 and April 27, 2007 builds, Records and the command line show conversation lines, choices and stored actions. In April, DyingMan has four states and four choices. A Hero's Delivery shows the quest start message, both tasks and their goals. The app also lists actors and their templates, items, rules, icons and the April journal. The Dialogue viewer displays stored actions as text. Speaker identity and task-text timing remain open.
- Note on The Elder Scrolls Travels: Oblivion (PSP prototypes): Bethesda `f19d4246b` on Shared `87b2c796` passed the Dialogue and quest Records replay on Windows and Ubuntu through all six original UMD images and their expanded installs. The frozen Windows release CLI at `593bae02` on Shared `1a117866` matched the UMD results. All 30 Records summaries and 50 full record views matched. The five populated discs retained DyingMan’s authored targets. January 31 retained the Quest_test_1 link to RH1_1. April kept the stored no-start and duplicate-state cases and two distinct Opening_Scene record IDs. June returned zero conversations and quests. The interactive viewer remains qualified separately on its tested revision.
- Note on The Elder Scrolls Travels: Oblivion (J2ME, China): The 2007-9-10 build recolors some sheets through palette pairs in its atlases; the app applies them to the level art (wall tiles on five levels) and to the frames each atlas cuts, so the ten recolored actor sets show the game's colors as sprite sets in Assets and in sprite render; a sheet PNG on its own still shows its stored colors. Explore > Maps showed l01_1 in both builds on December 4, 2026. The September 10 walls were green and the September 20 walls blue-gray. The other levels and the actor sprite palettes still await a GUI look.
- Note on The Elder Scrolls Travels: Oblivion (J2ME, China): The original December 4, 2007 Motorola A1000 JAR is qualified for these portable workflows. Bethesda `f19d4246b` on Shared `87b2c796` reported 1,261 Records entries, including 75 conversations, in both Windows and Ubuntu. The September 10 and September 20 JARs reported 1,307 and 1,261 records respectively. All seven MIDI entries across those three JARs rendered through the loose-file, named member and whole-JAR routes. The two stored WAV effects copied through byte for byte. Across 7,323,354 MIDI channel samples, Windows and Ubuntu differed in 540 samples by one PCM16 unit. The earlier `90e2f7ffd` replay covered 17 December map export cases. December native viewer coverage remains open.
- Note on The Elder Scrolls Travels: Oblivion (PSP prototypes): Bethesda `90e2f7ffd` on Shared `87b2c796` matched the original metadata for all 62 PSP music tracks, including 54 stored forward loops, on Windows and Ubuntu. Three 44.1 kHz stereo WAV exports matched direct FFmpeg output on each operating system. The two FFmpeg versions differed by at most 19 signed PCM16 units. Native playback and loop behavior remain open.
- Note on The Elder Scrolls Travels: Oblivion (J2ME, China): Bethesda `fbc464787` on Shared `87b2c796` built the Standard MIDI Assets preview in portable and WinUI products with matching Core DLLs. All 87 focused tests passed. On Windows and Ubuntu the Assets loader prepared all seven original MIDI members from the two September JARs and the December Motorola A1000 JAR. Every prepared WAV matched the corresponding CLI export on that operating system byte for byte. The two September 10 WAV effects still copy unchanged. Interactive Assets transport remains open.
- Note: Bethesda `b170b00c8` on Shared `654c9446` exported 86 Oblivion Mobile wall maps from five original JARs with pixel matches, including 40 maps that use half-cell blockers. In the June 9 PSP prototype, `sprite info` and `sprite render` accepted each of the five loose texture dictionaries and the corresponding members in `GR.ARC`. All 648 exported PNGs matched the original pixels.
- Note: The delivered Windows and Ubuntu alpha CLIs on Bethesda `b2dde067` and Shared `654c9446` matched the independent references for 86 Oblivion Mobile wall maps and 648 Oblivion PSP texture exports. All 321 map PNGs and 648 texture PNGs matched across platforms byte for byte. The earlier `eb8610494` portable Windows run also matched the reference pixels. The combined Windows package `92036b4a` on Shared `009448eb` matched all 86 maps and 648 original texture exports, including byte equality with all 969 Windows alpha PNGs. Combined original-data replay. The Ubuntu alpha also produced identical Rhalta Zone 1 and 2 GLBs from the original UMD image and expanded build. Zone 2 matched the earlier Windows GLB byte for byte. The delivered Ubuntu CLI also returned the same four DyingMan conversation states and authored choice targets from the January 31 and April 27 UMDs and their expanded builds.
- Note: The Windows alpha `b170b00c8` rendered both Rhalta starts from the original January 31 PSP disc with the original lens and a five-degree downward pitch. The original Zone 2 camera briefly tilts farther downward on entry. The offscreen comparison above measures the successor against both original scenes.
- Note: In the same build, Oblivion’s Dialogue Lines view showed both original result-script statements beneath Camilla Lollia’s response in A Plot Revealed and identified the source as INFO `0008587C`, response 1.
- Note on The Elder Scrolls Travels: Oblivion (PSP prototypes): Bethesda `f01d5c5b` on Shared `010a88c0` played the torch texture automatically in the original January Rhalta Zone 2 in Explore → Maps. Fixed-camera Direct3D captures also verified the independent additive water-drip pass. The original January 31 and February 1 archives carry matching keyframes and references for 18 MatFX animations and 21 translation tracks, scoped to their own resource dictionaries. Both zones still exported first-frame GLBs that matched byte for byte across the two discs. The Windows offscreen replay on `5e33e8ba6` and Shared `3bae9a61` confirmed motion at 0.37 seconds. A close view of the independent MatFX pass changed 1,674 pixels beyond the quantization tolerance, with no above-tolerance change between repeat captures at rest. Original data and Windows replay
- Note: The combined Windows package `268f3509` on Shared `3a54ec79` passed the same original-data map and texture checks. Its 321 map PNGs and 648 texture PNGs matched the Windows alpha files byte for byte.
- Note on The Elder Scrolls Travels: Oblivion (PSP prototypes): The Windows-built Dialogue donor `c47d6014` on Shared `010a88c0` followed DyingMan’s authored choices on all five original UMDs that contain conversations. The June 2006 UMD returned no conversation states. These checks exercised the Dialogue data source without opening the viewer.
- Note on The Elder Scrolls Travels: Oblivion (PSP prototypes): Bethesda `f01d5c5b` on Shared `010a88c0` opened all six original PSP discs directly in Windows. The five discs with dialogue passed all four DyingMan choices and both history directions. The June 9 prototype reported that it has no conversation states. The later combined Windows package `92036b4a` on Shared `009448eb` reproduced all six original dialogue projections in its Core library, including each DyingMan response and choice ID. The combined package also passed all four choices and both history directions in native Dialogue on the original November 21 disc. November native replay. Combined package six-disc receipt.
- Note: December 19 combined CLI qualification. Bethesda `e8ebf0e59` on Shared `4e1c34e1` passed the original Oblivion Mobile passability check on Windows and Ubuntu. All 86 maps from five JARs matched the independent references. The same packages passed all 20 original June 9 PSP texture cases. All 321 map PNGs and 648 texture PNGs matched across the two packages and matched the earlier Windows replay byte for byte.
- Note on The Elder Scrolls Travels: Oblivion (PSP prototypes): Bethesda `15ff53769` on Shared `23cf1564` exported the January 31 Rhalta_2 scene from the original CHD and its extracted install on Windows. Both 82-texture GLBs matched the previously qualified `f01d5c5b` first-frame export byte for byte. Bethesda `633947000` on Shared `23cf1564` passed 31 focused tests, including the original discs for all six prototypes. The January 31 and February 1 discs produced matching textured top maps and matching 960 × 544 native start captures for both Rhalta zones. The four native PNGs also matched the prior qualified images byte for byte. In Sandbox, the January disc listed 72 worlds with a PSP badge. Rhalta_2 opened a settled textured map, drew the 3D scene with one right panel, and kept the selected zone on return to 2D. The app exited normally. Exact current Rhalta replay. Entry transition and owner visual review remain open.
- Note: Bethesda `90e2f7ffd` on Shared `87b2c796` passed all 86 original Oblivion Mobile J2ME maps and 20 June PSP texture cases on Windows and Ubuntu. All 321 map PNG pairs matched in decoded pixels and differed only in compressed image data. All 648 PSP texture PNG pairs matched byte for byte across systems and matched the original pixels through the loose-file and GR.ARC routes. Bethesda `649919049` on the same Shared pin also verified the 86 passability rasters and all 1,460 original JTM half-cell marker inspections through the Windows package’s map document source. The interactive replay on that package remains open.
- Note: The actual frozen Bethesda `593bae02` Windows and Linux delivery CLIs on Shared `1a117866` reproduced both original Rhalta zones from the January and February PSP prototypes. All 18 commands passed. All 9,312 geometry buffer views, 372 decoded GLB image entries and four top-map pairs matched the prior export and across operating systems. Live native animation, camera framing and the Records-to-Maps interaction remain open.

Symbols: **✓** (Yes) works in the app; **◐** (Partial) works, with the gaps listed under the table; **✗** (No) not available; **CLI** the command line has it and the GUI does not yet; **?** (Unknown) not enough evidence yet to rate it, usually because it has not been tried on that build; **n/a** (N/A) the build has no such content; **⊘** (Unsupported) a release that is out of scope: no support is planned.

Columns: **Records**: record views, formatting and scripts; **Dialogue**: conversation trees, stepping and speakers; **Audio**: sound effects, voices and music; **Video**: movies; **Mesh**: model previews, thumbnails and animation; **World**: 2D and 3D maps; **NPC construction**: everything that decides how an NPC or creature looks: race, FaceGen, head parts, hair, body, equipment and tints; sprites in the classic games; **Saves**: saved games.
