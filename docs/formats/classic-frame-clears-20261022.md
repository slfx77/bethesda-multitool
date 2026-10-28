# Frame clears: what Battlespire, Daggerfall, Shadowkey and Oblivion PSP draw where nothing is drawn, read 2026-10-22

**Sources.**
- **Investigation and binding verification:** `TestOutput/re-batch-20261022/frame-clears/REPORT.md` (its Verification
  section lists the verifier's 18 findings: every central address and number reproduced with the verifier's own LE, E32
  and PRX loaders, new emulation on synthetic spans, solid-angle coverage and its own Oblivion PSP pack reader),
  `RESULT.json` (package proposal 0), `scripts/`, `out/` and `verify/` beside it. No game file was copied.
- **Implementation:** package `TestOutput/classic-frame-clears-20261022/` (NOTES.md; its `receipts/` hold the Python
  walks that pin the retail values the tests use).
- **Labels:** [Read] code at the stated address; [Emulated] the executable's own bytes run in an emulator; [Measured]
  counted over retail data; [Inferred] reasoning beyond those; [Assumed] a stated choice; [Open] not settled.
- The Brotherhood of Steel clear (black on both consoles) is `bos-level-worlds.md` section 17.4; Redguard's sky and
  MainLoop clear are `redguard-rg-exe-sky-20261015.md`. Arena exteriors: ACD.EXE's sky and water background is the
  exterior clear (`arena-acd-exe-exterior-sky-20261026.md`); Arena interiors were not examined.

**Verdict.** None of the four engines shows the viewer's linear 0.04 gray, sRGB (56, 56, 56), where no geometry covers
the view. Each paints its own color first: Battlespire a solid x555 word per level, a Daggerfall building or dungeon
palette index 0xDF, Shadowkey its sky (black when there is none), an Oblivion PSP zone its CZone command 6 color. BMT
declares each as a 1 x 1 screen background (`ClassicSolidScreenBackground`, section 5). A Daggerfall exterior's clear is
its sky (section 2), which BMT draws as `DaggerfallSkyBackground` (daggerfall-fall-exe-exterior-sky-20261026.md). An
Arena exterior's clear is the sky and water ACD.EXE paints before the scene, which BMT draws as `ArenaSkyBackground`
(arena-acd-exe-exterior-sky-20261026.md).

| Engine | Background in retail | Varies by | BMT draws |
|---|---|---|---|
| Battlespire | x555 word: (8, 8, 8), or (123, 123, 123) on haze-444 levels; (8, 8, 8) after a door into any retail zone; (33, 33, 214) under water. A sky sheet above the player on 5 lines, a water plane on 4 | level, zone (a door state), water | per LEVELS.TXT line: (123, 123, 123) for haze 444, else (8, 8, 8); on lines 2 to 7 the sky sheet, the water plane where no geometry covers the view and the under-water state over it (battlespire-game-exe-sky-water-20261027.md) |
| Daggerfall | buildings and dungeons: index 0xDF, (12, 12, 12); under water 0x6B. Exteriors: the SKYnn.DAT band, solid 0x77 in fog, the night sky | time, weather, climate | dungeons: PAL.RAW entry 0xDF; exteriors: FALL.EXE's sky |
| Shadowkey | the .zsk sky instead of a clear; the no-sky clear is black | zone | black for every zone |
| Oblivion PSP | RwCameraClear in the zone's CZone command 6 color every frame; a sky dome covers it in 22 of 72 zones | zone | the zone's command 6 RGB |
| Arena | exteriors: a WATERANI.RCI frame below the horizon, the sky band and its objects above; one index (0x64) over the band in fog by day | time, weather, location | exteriors: ACD.EXE's sky and water; interiors unchanged |

## 1. Battlespire (GAME.EXE)

- **Background record** [Read]: the span set-up sub_6ee1c (from sub_3d054 at 0x3D2B1) builds record 0x5E7E6C every
  frame, flags +0x91 = 8 and +0x64 = 0; in mode 0x10 (the only retail mode) its color dword +0x44 is the u16 at 0xF22EC
  in both halves (0x6F092..0x6F0AF), its span routine +0x40 the x555 fill 0x8BF5C (0x6F0DB), and it sorts last (key far
  x 25.0). sub_6f8a4 (from the renderer sub_898d0 at 0x898FF) fills every uncovered span with it and sets [0x419054] = 1,
  so the water pass skips haze there.
- **Emulated** (investigator and verifier): the words 0x0421, 0x3DEF, 0x109A and controls fill 307,200 of 307,200 pixels
  of an empty 640 x 480 view (5 halfwords spill past each row's end); an overlay control gives 0 fills.
- **Writers of 0xF22EC** [Measured: fixup scan and raw byte search, exactly six]: at level load 0x26390 (0x3DEF) and
  0x2639C (0x0421), chosen by `cmp word ptr [0xDA40C], 0x1BC` at 0x26385 (the LEVELS.TXT haze column, record +0x21),
  saved at 0x26426 to [0x3C33C0]; sub_1109a: 0x110F9 (0x109A when the eye is below the water level [0x16C23C]), 0x1116E
  (the saved word), 0x111A3 (0x3DEF) and 0x111B9 (0x0421) for zones. sub_6fb24 and sub_6fbe8 read it but are dead.
- **Zones** [Read; Measured]: in a zone (a 38-byte kind-100 STRU record under a door OBJD) sub_1109a sets the far
  plane to 1500.0 and loads 0x3DEF with HAZE.444 when the record's +0x1A is set, else 0x0421 with HAZE.555. All 56
  retail zone records (in 27 levels and the truncated entry C; this note said 26 files until 2026-10-27) hold
  +0x1A = 0, so in a zone the clear is (8, 8, 8), on Lv5 and Lv7 too. ⛔ A zone applies after the player passes its
  door: the player's sub-level [0x16C1AC] is a state the door function sub_4d153 sets, not the inside of a zone object
  (read 2026-10-27, battlespire-game-exe-sky-water-20261027.md section 5, Z-1).
- **Where BMT opens** [Measured, package receipt `bs_start_zones.py`]: the start BMT opens at lies outside every zone
  object of its level on L5 (the user marker IDNB 635; 20 zone objects) and on L8 (Lv7; IDNB 267; 1 zone object), by
  each zone object's bounding sphere about its POSI and by its placed mesh box under Rz(Z) Rx(X) Ry(-Y) (Ry(+Y) agrees).
  Of the start-like markers, 3 of L5's 46 lie in a zone object's box (12 in its sphere) and none of L8's 33. These are
  facts about the geometry only: a zone being a door state, the view shows the main area's state, as a level's own
  load does unless its start marker's parent is a zone owner (0x23722; not traced for retail,
  battlespire-game-exe-sky-water-20261027.md section 6.2, O-Z1).
- **Lines** [Read]: level L reads its settings from LEVELS.TXT line L (level 8 from line 7; 0x22F44..0x22F8C). Retail:
  17 lines, haze 444 on lines 5 (Lv5), 7 (Lv7), 11 (Dm4) and 12 (Cf1, the first DMKK line), 555 on the other 13. DMKK
  is named twice (444 then 555): two levels that load one file, each with its own haze.
- **Colors** [Measured; Assumed widening]: each word lies in its haze table's level-0 range (HAZE.555 0..1, HAZE.444
  15..17, HAZE.666 (4..6, 4..6, 24..26)), so geometry fades into the clear at the far distance. Bit replication
  ((v << 3) | (v >> 2), BMT's convention for every Battlespire x555 color): 0x0421 (8, 8, 8), 0x3DEF (123, 123, 123),
  0x109A (33, 33, 214). Near miss: a plain << 3 gives (120, 120, 120) for 0x3DEF (it agrees on 0x0421).
- **Sky sheet and water plane** [Read; Emulated]: a column 5 name not starting with 'x' (0x262DC) enables a scrolling,
  full-bright textured plane 400 (Lv2) or 600 (Lv3, Lv5, Lv6, Lv7) above the feet (sub_71c00, sub_6a1c0); water2.bsi
  at the water level on Lv3 to Lv6 (sub_71370). Both are drawn over the clear; their rules, and what BMT draws of them
  since 2026-10-27, are battlespire-game-exe-sky-water-20261027.md.

## 2. Daggerfall (FALL.EXE 1.07; the 1.0 CD build agrees)

- **Gap fill** [Read; Emulated]: the span renderer sub_12A870(mode) calls sub_12A98B, which returns at once with mode & 2
  and otherwise fills every row's gaps with the byte [0x12B504] (0x12A9BC..0x12A9E1). sub_10B11 passes mode 2 for
  exteriors ([0x1789FA] == 1, 0x10E21) and mode 0 otherwise (0x10E2D). Emulated unpatched on synthetic spans: modes 0
  and 1 fill 580 of 580 gap pixels and leave the spans; modes 2 and 3 change nothing.
- **The byte** [Read]: the main loop copies [0x196283] to [0x12B504] at 0x10232..0x10237 after the frame body, so a
  frame fills with the previous frame's value. sub_50C23 (0x50C31..0x50E2E, emulated over 10 states) stores 0xDF in
  buildings and dungeons, day or night; 0x6B when the eye is below the dungeon water; outdoors 0x77 by day in fog
  weather, else 0 (unused by mode 2). At night with weather above 1, sub_3478D fills the whole view with 0xDF.
- **Colors** [Measured]: through PAL.RAW (loaded at 0x4FEC7; identical in the Steam install and the 1.0 CD; that play
  never rewrites entry 0xDF is Inferred from BMT's PAL.RAW note that FALL.EXE rewrites entries 1 to 31 and 255): 0xDF
  (3, 3, 3), promoted by bit replication (12, 12, 12); 0x6B
  (48, 77, 101); 0x77 (117, 117, 117). Near misses: ART_PAL.COL gives 0xDF (15, 15, 15); a plain << 2 agrees on 0xDF
  and differs on 0x6B (48, 76, 100) and 0x77 (116, 116, 116).
- **Exteriors** [Read+Emulated]: the sky pass sub_3478D writes every byte of the 3D view before the scene (mode 2 fills
  nothing), so the sky IS the exterior's frame clear: the SKYnn.DAT band by day (time step by minute, set by climate,
  weather and day), 0x77 in fog, the NIGHTSKY band or 0xDF at night. BMT draws it as `DaggerfallSkyBackground`; the rules,
  the default moment and the haze tables `DaggerfallSkyFile` once called padding are in
  daggerfall-fall-exe-exterior-sky-20261026.md.

## 3. Shadowkey (6r51.app)

- **Clear or sky** [Read 0x10016CB8..0x10016D4C]: when this[0xBE0E] is set and the sky entity [[sb+0x62C]+0x54] has a
  buffer, the sky drawer 0x10057890 runs and nothing is cleared; otherwise 36,608 words (176 x 208) of this[0x5B4] are set
  to this[0x630] | 0x7FFF0000.
- **this[0x630] = 0** [Measured]: constant propagation over all 259,398 ARM words finds one store to base + 0x630 on a
  non-stack base, the constructor at 0x10010150 (r7 = 0).
- **Displayed** [Read; Measured]: the present pass 0x1005DFE0 shows a word's low 16 bits through the zone's .zlu table;
  entry 0 is 0 in 21 of 21 zones (control: no table is the identity), so the clear displays black.
- **Coverage** [Measured]: the 12 outdoor skies share a 30-vertex mesh closed around the eye (100%); the 9 interior sky
  caps cover 3.5 to 4.7% of the directions, and their texels are all zero, as are 4 outdoor skies' (delfhide, fearfrst,
  lakvan, raiders). Undrawn interior pixels keep the previous frame (nothing else writes the frame buffer).

## 4. Oblivion PSP (EBOOT 2007-1-31)

- **The clear** [Read in 2007-1-31 only]: the camera controller [0x2D65B8] calls 0x21162C every frame (0x23B2C..0x23B6C,
  the last a delay slot, in 0x23A0C) with the RGBA at +0x10 and mode 6, ORed with 1 (image) when +0x12E is set. That this
  comes before the zone, sky dome and world draws is [Inferred]. 0x21162C calls standard function 21 (0x9C = 0x48 + 4 x
  21), the device pair (0x15, 0x226954) at 0x2EB1EC, which packs the bytes and calls the driver clear 0x228E78 (GE
  CLEAR). Naming it CAMERACLEAR, RenderWare's camera clear, follows the public RenderWare enum [Inferred]. libgu's
  sceGuClear and sceGuClearColor are unreferenced.
- **The color** [Read]: the CZone command reader 0x889A0 (jump table 0x2C5ED0, slot 6 = 0x88B20) stores command 6's
  R, G, B, A at zone+0x154; each zone frame 0x626C8 copies it to the controller's +0x10, sets +0x12E = 1 and the fog
  color, while zone+0x19C == 0 (its default; no CZone command writes it). Default color 0, 0, 0, 0 (0x87D74). The reader
  handles commands in stored order, so a later command 6 overwrites an earlier one. In the 2006-11-21, 2007-1-11 and
  2007-2-1 EBOOTs only the command 6 handler was located (slot 6 of the jump table); their clear path (0x21162C, 0x626C8,
  0x23A0C) was read only in 2007-1-31. The 2006-6-9 and 2007-4-27 readers were not located [Open]; 2006-6-9's CZone
  sections carry 17 commands (0 to 16) where every later build's carry 18, so its command 6 cannot be assumed to share
  the later slot layout by count alone. The display's frame buffer format (5650 or 8888, which decides whether the color
  is quantized) is [Open].
- **Census** [Measured]: every CZone of the six builds carries one four-byte command 6. 2007-1-31 (and 2007-2-1): 72
  zones, 24 distinct colors, 13 black; 22 with a CSkyDome (which covers the clear, [Inferred]); of the 50 without, 11
  black, 6 within 8 of (56, 56, 56) (RhaltaOb (62, 50, 50)), the largest difference 109 (Anticlere (165, 138, 0)).
  2006-11-21: 61 zones, 10 with a dome; 2007-1-11: 71 and 20; 2006-6-9: 2 zones, (156, 89, 0) and (19, 81, 62);
  2007-4-27: 3 zones, (35, 35, 35) and twice (214, 134, 0).

## 5. What BMT draws

- **The source.** `Core/Worlds/ClassicSolidScreenBackground.cs`: one opaque texel of the color, stretched by Shared over
  the viewport unfiltered; a content key from the color ("ClSol" and the RGB bytes); no clock (0 frames a second) and
  first frame 1, the Redguard sky's (`RedguardSkyClock.FirstFrame`), so a clear shown first in a Maps pane seeds the
  pane's background counter where a Redguard sky starts (the Brotherhood of Steel clear keeps its own source and first
  frame 0, section 17.4 of its spec). Every adapter's Inspection panel gains a Background line read from the document.
- **Battlespire** (`BattlespireWorldSceneBuilder.FrameClear`): the word of the LEVELS.TXT line the scene's key draws,
  the light's line (a level's own entry its first line, a line's entry that line; DMKK's entry 444, its night line
  555), as GAME.EXE gives each level number its own line; which line DMKK's own entry shows awaits the owner's
  confirmation (section 6). A level no line reaches takes 0x0421 [Assumed]. A line that turns on a sky sheet or a
  water plane (retail lines 2 to 7) declares `BattlespireEnvironmentBackground` instead: the same clear with the sky
  sheet, the water plane where no geometry covers the view and the under-water state (0x109A with HAZE.666)
  (battlespire-game-exe-sky-water-20261027.md section 7). Not modeled: the zone state (a door state, section 1), the
  geometry's haze and the water's tint of the geometry behind it, and the under-water word below y 10,000 on a line
  with neither element (owner call O-5 (a); no retail level reaches it).
- **Daggerfall dungeons** (`DaggerfallDungeonSceneBuilder.FrameClear`): PAL.RAW's entry 0xDF from the install (read
  once, as the town automap reads it); without a readable PAL.RAW, retail's (12, 12, 12) with the reason in the
  summary. Not modeled: the underwater 0x6B and the one-frame lag. Building interiors are not a BMT world entry.
  Exteriors draw FALL.EXE's sky, their frame clear (`DaggerfallSkyBackground`, daggerfall-fall-exe-exterior-sky-20261026.md).
- **Shadowkey** (`ShadowkeyWorldSceneBuilder.FrameClear`): black for every zone, behind the zone reader's sky node; in
  an interior, where the game keeps the previous frame, black is a stated approximation.
- **Oblivion PSP** (`OblivionPspWorldZone.ClearColor`, `OblivionPspWorldSceneBuilder.FrameClear`): the red, green and
  blue of the LAST command 6 across the CZone sections (as the reader overwrites), alpha ignored; a zone without the
  command black (the default); a last command of another length gives no background, and the Inspection line says why.
  The 2007-1-31 clear path is Assumed for 2006-11-21, 2007-1-11 and 2007-2-1, and the whole reading for 2006-6-9 and
  2007-4-27. A zone's CSkyDome draws over the clear first (camera-centered; placed-objects doc section 11).
- **Arena** (`ArenaSkyBackground`, arena-acd-exe-exterior-sky-20261026.md): generated cities and their wilderness
  windows draw ACD.EXE's sky and water at the new game's noon in clear weather; interiors and the map levels and chunks
  opened by file keep the viewer's clear, and the Inspection panel's Background line says why.
- **Not affected:** `ShadowkeyNativeCapture` (the Assets pane's model-pack preview, a model on the preview's own
  appearance, no zone) keeps the browser's 0.04 gray.

## 6. Open

- Battlespire: which LEVELS.TXT line DMKK's own entry shows (BMT: line 12, haze 444, the light's line; line 13's entry
  shows 555): a decision pending the owner's confirmation. Whether a level no line names can be loaded at all. The sky
  sheet and the water plane are battlespire-game-exe-sky-water-20261027.md (its section 6.2 holds their open items);
  how a zone applies is answered there (a door state, section 5).
- Daggerfall: closed. The exterior sky landed (daggerfall-fall-exe-exterior-sky-20261026.md, whose section 8 holds its
  own open items).
- Shadowkey: interiors draw black where the game keeps the previous frame (owner).
- Oblivion PSP: the display pixel format (5650 or 8888); the 2006-6-9 and 2007-4-27 CZone readers; the clear path in
  the builds other than 2007-1-31.
- Arena: exteriors draw ACD.EXE's sky and water (arena-acd-exe-exterior-sky-20261026.md, whose section 8 holds its own
  open items); the frame clear of Arena interiors was not examined.
