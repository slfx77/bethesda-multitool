# Fallout Tactics

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## Notes that followed `sprite info` in the command list

```text
#   Fallout Tactics .zar (--game tactics|ft, auto-selected by extension; loose or as a .bos entry;
#     `Core/Formats/Tactics/TacticsZarImage`, read off BOS.exe's own ImageZAR — read FUN_006f7d50,
#     rows FUN_006f8c50, decode FUN_006f9a10/FUN_006f9cd0): `<zar>` NUL + ASCII version (2..4) NUL,
#     u32 w/h @8/@12, u8 hasPalette @16, u32 count @17 (256), count x B,G,R,x @21, u8 shadowIndex
#     ONLY when version > 3, u32 dataLength, then the RLE block (data + length == file size,
#     839/839 gui ZARs; 31,127/31,127 tile-embedded). Per row until x == width: c = u8, mode = c & 3,
#     count = c >> 2 — 0 = count TRANSPARENT, 1 = count OPAQUE indices, 2 = count (index, alpha)
#     PAIRS, 3 = count ALPHA bytes at palette[shadowIndex] (shadow / outline strokes). Runs never
#     cross rows; count may be 0 (an empty mode-2 byte precedes a row that starts in mode 3).
#     ⚠ NOT zlib. ⛔ The four codec families the board once "refuted" were all run from the WRONG
#     OFFSET (1045): the shadow byte and the u32 length move the data to 1050, and the
#     2-bit-mode / 6-bit-count family IS the codec (controls: data @1045 0/839, correct 839/839).
#     ⚠ 4,534 of the tile-embedded ZARs are v3 and carry NO shadow byte — reading one scores 0/4,534.
#   Fallout Tactics .til/.spr (--game tactics|ft, auto-selected by extension, beside the .zar the ZAR
#     track shipped). Both are containers around the same <zar> RLE codec, so both decode to RGBA.
#   .til = `<tile>` v6..10 + `<tiledata>` v1 (readers FUN_006f04c0 / FUN_006f0740 in
#     C:\dev\phoenix\map\tile.cpp; writers FUN_006f03a0 / FUN_006f0ab0). Header: u8[3]
#     bounding_box_size, i32 x,y foot_position (SIGNED), i32 w,h image size, u8 type, u8 material,
#     then a VERSION-SHAPED flag word. `<tiledata>`: u32 count, then per image an embedded <zar> +
#     8 RAW BYTES, then ONE shared palette handed to every image (FUN_006f0da0). 29,957/29,957
#     consume the file exactly; 31,127 images; each image's own palette is byte-identical to the
#     shared one 31,127/31,127. ⚠ A ZERO count returns BEFORE the palette.
#   ⚠⚠ THE FLAG WORD IS NOT A u16 ON EVERY VERSION — and v8 is NOT the legacy form. The reader takes
#     a throwaway byte on every version below 9 and THEN branches: `if (v < 8)` a byte giving bit 0,
#     on v6 only a SECOND throwaway, then a byte giving bit 1; `else if (v < 10)` a FULL u8 — the
#     branch V8 TAKES; `else` a u16. Record lengths 34/33/32/31/33 for v6/v7/v8/v9/v10; retail ships
#     all five (1,485/4,479/1,850/11,250/10,893). The throwaway is 100 on all 7,814 sub-v9 tiles,
#     v6's second is 0 on all 1,485, and v8's flag byte is 0 on all 1,850.
#   ⚠⚠ A u16 reader DESYNCHRONISES 17,214 files (v9 11,250 + v7 4,479 + v6 1,485) and SILENTLY
#     MIS-VALUES 1,850 more: v8's throwaway+u8 spans the same two bytes, so those files still tile
#     and merely read their flags as 0x0064 = 100 instead of 0. ⛔ Do not fold the two into one
#     "19,064" figure — an exact-tiling check CANNOT see the v8 error; only the flag census can.
#   ⚠⚠ FLAG BITS ARE NOT CONTIGUOUS — Ethereal 0, Window 2, Cover 3, Climbable 4, NoShadow 5,
#     Invisible 7, "No Alpha" 10, Trellis 11, each fixed by the editor widget it binds to
#     (FUN_00642910 creates + FUN_00645b30 reads back + FUN_00645d30 writes out). Retail sets exactly
#     those eight plus unnamed bit 1 and NEVER 6, 8, 9 or 12-15 — which is what refutes the obvious
#     contiguous-0..7 reading (it predicts bit 6 traffic and no 10/11; the data is the opposite).
#   ⚠⚠ SAY HOW FAR THAT CENSUS REACHES: every set bit is on a v9 tile (215, bits 0-3 only) or a v10
#     tile (4,470) — v6, v7 and v8 set NOTHING (their legacy bytes are 0, and v8's flag byte is 0 on
#     all 1,850). So the contiguous-reading refutation rests on v10 alone and NOTHING here speaks for
#     the 7,814 tiles below v9. Bit 1 likewise is a v9/v10 flag (103+51), NOT a product of the
#     `v < 8` reconstruction path, which retail never exercises with a non-zero.
#   Type (u8) 0 Wall / 1 Floor / 2 Object / 3 Stair / 4 Roof; material (u8) 0 Stone / 1 Gravel /
#     2 Metal / 3 Wood / 4 Water / 5 Snow. ⚑ CONFIRMED OUTSIDE THE BINARY by the artists' naming
#     convention Set_Type_Material_Name: 28,606/29,572 (96.7%) and 28,311/28,932 (97.9%).
#     ⚠⚠ Material 5 scores 0/808 on that oracle — every Snow tile is NAMED "Gravel" — and is settled
#     instead by its PATH: 808/808 live under a Snow directory. A control that cannot reach a
#     population says nothing about it.
#   ⚠ 382 tiles carry a type outside 0..4 and 214 a material outside 0..5; ALL are v6/v7 and the
#     game's own switch tolerates them. Surface the raw value, never clamp.
#   ⚑ The 8 bytes beside each image are a per-image DRAW OFFSET and a multi-image tile is an
#     ANIMATION: FUN_00782530 picks record `counter % count` and adds its dwords to the draw x/y.
#     The art shows it too — the 11-image Generic_Floor_Water_GoopBubCENTRE renders as a bubble cycle.
#   ⚑⚑ THE MISSION GRID'S `<tile>` RECORD IS THIS HEADER — the "33-byte record with four unexplained
#     u32s" is a v10 header (10 B framing + 23 B body) and the dwords are foot_position + image size.
#     ⚠ The mission-side ranges (-40..352, 5..507, 5..581, 5..489) are CONTAINED IN the standalone
#     corpus's (-40..352, 5..507, 2..581, 2..489), not equal — they agree exactly on foot_position
#     (119 negative x included) and differ only in lacking the smallest images.
#   .spr = `<sprite>` v4 -> u32 sequences -> u32 `<spranim>` v1 headers, each stating the ABSOLUTE
#     offset of its `<spranim_img>` block. A block is version '1' RAW or '2' u32 inflatedSize + one
#     raw zlib stream; retail ships 1,586 raw and 3,025 zlib and 810 of the 918 FILES hold at least
#     one raw block, so a zlib-only reader rejects 88% of them. Body = four LAYER palettes
#     (base/skin/hair/tcol, FUN_0070b3a0) then per (frame, direction, layer) a present byte, i32
#     ox,oy RELATIVE TO THE FRAME RECT, and a palette-less <zar>. 918/918 walk; 4,611 animations;
#     842,176 embedded ZARs.
#   ⚠⚠ v1 iterates frame/direction/layer, v2 iterates LAYER/direction/frame — reading one in the
#     other's order desynchronises after the first present flag.
#   ⚠ A v2 block's COMPRESSED length is stored nowhere, so only its inflated body can be checked.
#   ⚑⚑ ELEVEN OF THE TWELVE SEQUENCE EVENT CODES ARE SOLVED (editor dialog FUN_00449300 binds a
#     caption to a callback; each callback pushes one constant into FUN_0070b7c0(seq, pos, value)):
#     -2 Anim Delay, -3 Anim Rate, -4 Anim Repeat, -5 Anim Goto, -6 Start Overlay, -40 Left
#     Footstep, -41 Right Footstep, -42 Weapon Fire, -43 Weapon Release, -44 Sound start, -45 Pickup.
#     ⛔ CORRECTS three earlier inferences: -44 is Sound start not Weapon Fire (-42), -3 is Anim Rate
#     not Anim Goto (-5), -5 is Anim Goto not Anim Delay (-2).
#   ⛔⛔ THE TWELFTH, "Special Key" = -1, IS INFERRED, NOT READ FROM THE BYTES. Its callback
#     0x0044ab30 (a LAB_ the Ghidra dump never decompiled; disassembled from the retail exe) prompts
#     "Type in Special Key List" (0x00898bbc), splits on "," and makes its ONE append call with each
#     element's AUTHOR-TYPED value parsed by 0x007a31ba. No negative literal exists between
#     0x0044ab30 and its ret at 0x0044ad8d; the only -1 is a "nothing selected" sentinel. The button
#     is an escape hatch for typing raw entries — -1 is OUR name for a code the game never emits
#     (0 of 7,043 retail sequences). Harmless, but never quote it as measured.
#   PARAMETER COUNTS come from the player FUN_0044e9a0 ALONE: -43 cursor+4, -5 cursor read FROM the
#     next entry, -4 cursor=0, -3 cursor+1 into the field the wrap resets to 0x42=66 then falls
#     through to default +1, -2 cursor+2, default +1. (The Anim Goto callback corroborates: it
#     appends -5 and then a SECOND, atoi'd entry — code and parameter, exactly as the player eats.)
#   ⛔⛔ DO NOT CLAIM "stepping by 1+params lands on the array end on 7,043/7,043" AS A FALSIFIER — it
#     cannot discriminate. Scoring 16 tables over those sequences, 14 land exactly and 13 of those
#     are WRONG (the ALL-ZERO table included; also -43 given 0/1/2/4 and dropping -5, -3 or -2).
#     Stepping by >=1 reaches an array's end unless an assumed parameter runs off the tail; only a
#     count on a code that occurs LAST fails (-4:1 -> 6,498; -6:1 -> 7,042).
#   ⚑⚑ THE CONTROL THAT DOES DISCRIMINATE IS THE FRAME AXIS: a non-negative entry is a frame index
#     and must be < its animation's frame count. True table: 9 of 64,316 out of range. All-zero 294;
#     -43:0/1 184; -43:2 148; -44:1 188; -3 dropped 117; -2 dropped 11. ⚠ It cannot reach -5 (its
#     parameter IS a frame index) or -43 given four.
#   ⚠ Those 9 are NOT all "authored off-by-ones": 5 sit exactly one past the last frame, 4 sit
#     FURTHER past. Four sequences are off-by-ones (LeatherMale DeathFireOverlay, RaiderFemale
#     StandClimbdown, JammingTower DeathBrokenOverlay, Calc Pillar ClosingIn); Wolf DeathFireOverlay
#     runs 0..29 over 26 frames and TribalMaleLarge CrouchAttackRifleBurst carries a lone 21 over 11.
#   ⚠ Anim Rate parameters run 10..122 (111 events, default 66) and Anim Delay's two are 900 and
#     1200 — two scales for two meanings. NOTHING states a unit; do not call them milliseconds.
#   ⚑ The SPRITE material enum is 19 values, not 8 (FUN_00444fb0; names in .rdata 0x898604-0x8986a8):
#     0 concrete, 1 brick, 2 metal_thin, 3 metal_thick, 4 ceramics, 5 grass, 6 plant_hard,
#     7 plant_soft, 8 dirt, 9 gravel, 10 rock, 11 mud, 12 swamp, 13 water, 14 rubber, 15 ethereal,
#     16 carpet, 17 plastic, 18 glass. Retail uses only 3 (829) and 0 (89).
#   `sprite render <x>.spr` writes every animation as <name>_a<NN>_<Anim>_d<NN>_f<NNN>.png; -a/--animation <index|name
#     substring> narrows it. `sprite info` prints a header summary plus one row per animation (.spr) or per image (.til)
#     without decoding a .spr's pixels; since `fd09d435e` it then runs `sprite render`'s decode for its playback lines
#     (sprites-and-palettes.md; Read; not run on a .spr). Explore > Assets plays each (animation, direction) of a .spr
#     in stored frame order at our 10 frames per second: the file's own sequences and Anim Rates (no unit, above) are
#     not applied, and the canvas is the union of the frames' rectangles (sequence sizes not measured).
```

## Notes that followed `classic map` in the command list

```text
#   Fallout Tactics saves (core\user\save\*.sav) — `Core/Formats/Tactics/TacticsSaveFile`.
#   ⚑⚑ A save is NOT one mission file, it is an ARCHIVE of the game's user/$$current$$ directory:
#     a '<saveh>' v2 header (u8 flag, FIVE wide strings — speech path, title, save name, mission
#     name, in-game date — EIGHT '<zar>' slots and SIX floats; 65,019 B on the retail fixture) then
#     '<campaign_save>' v1 = u32 count + per entry (wide path, u32 length, a whole file). Snake.sav
#     tiles 273,875/273,875 with two entries: mission01.sav 104,330 and save.cam 104,378.
#   ⚑ TWO STRING ENCODINGS SHARE ONE u32 PREFIX, split by BIT 31: set = UTF-16LE code units, clear
#     = the ASCII form the <esh> property bags use — both occur in the SAME file, so read the flag,
#     never assume (0x80000000 alone is an EMPTY wide string). ⛔ "u32 1 then a lone 0x80 byte" is
#     refuted by the second <saveh> inside the archive. ⚠⚠ The SAME flag governs a world's <mph>
#     team roster: 127 of the 128 shipped missions write those names ASCII and ONE
#     (core/editor/ambientExample.mis) writes them wide, so an ASCII-only roster reader looks right
#     on the whole campaign and silently returns an EMPTY roster on that file (fixed 2026-09-07).
#   ⚠ The '<world>' container IS the mission's (size twice + zlib) but the version is 70 (shipped
#     missions are 68/69) and the payload does NOT open with '<mph>', so TacticsMissionFile.Teams is
#     EMPTY on a save world: it opens with the mission path, <sgd> v5 (72 B), the briefing, <SSG> v1
#     (20 B), <entity_file> v3 (52 class names) and a 12-byte entity-list header, first <esh> at
#     4,820. The roster comes from the world's '<Team>' v2 chunks instead
#     (TacticsMissionFile.ScanTeams — a SCAN of the undecoded entity section, run lazily): the
#     save's nine equal mission01.mis's nine by name and flag, wide in the save, ASCII in the mission.
#   ⚑⚑ A ZLIB STREAM'S END IS NOT CHECKED BY INFLATING IT. .NET's ZLibStream stops at the end of the
#     deflate data and silently ignores trailing bytes, so "the stream consumes the file exactly" is
#     NOT proved by a successful inflate that matches a declared size. The trailing big-endian u32 IS
#     the Adler-32 of the inflated data (RFC 1950), so compare it: TacticsMissionFile.TryParse does,
#     and 129/129 real worlds pass with zero unused bytes. This trap generalises to every container
#     that hands a reader a zlib payload.
#   ⚑ THE MISSION CORPUS IS 128 SHIPPED FILES: 103 inside the seven mis-*.bos / Mis-Main_0.bos
#     archives PLUS 25 LOOSE on disk (12 campaign under core/campaigns/missions/core,
#     core/editor/ambientExample.mis, 12 multiplayer under core/missions) — versions 68 x98 / 69 x30
#     (87/16 archived, 11/14 loose), so the loose files are not a version subset and "every shipped
#     mission" must include them. ⚠⚠ Windows file patterns are CASE-INSENSITIVE: enumerating
#     "mis*.bos" and then "Mis*.bos" returns the SAME seven archives, and counting that list without
#     de-duplicating is how a bogus "206 missions / 207/207" figure reached shipped source comments
#     on 2026-09-06 (2x the truth in both version terms). Count once, and say which population.
#   ⚠⚠ The briefing text is NOT byte-verbatim in loc-mis_A.bos's MIS_01_Speech.txt — the shipped
#     file wraps lines and writes paragraph breaks as literal \n escapes; only after dropping the
#     escapes and layout whitespace do the save's 1,431 non-blank characters match its MISSION_BRIEF
#     block. ⛔ Do not assert raw containment: it fails after 308 of 1,732 characters.
#   ⚑ save.cam = '<campaign>' v21 (distinct from the shipped bos.cam v19): 65x34 grid, 95 CVARs,
#     27 locations + 30 special encounters as <esh> bags, 109 '<random_force>' v2, 232 stock rows,
#     66 recruits. ⚠ 'varTableHeader' NUL '1' NUL is a BRACKETLESS tag — match it literally.
```

## Records: templates, property types and triggers (TAC-RECORDS-2, 2026-11-30)

Measured on the Steam install's layered mount (loose `core\` first, then `core\*.bos` by name) with the read-only
scripts of `TestOutput/matrix-plan-20261116/TAC-RECORDS-2/tools` (m01 to m12). Records: `TacticsRecordSource`,
`TacticsTemplateRecords`, `TacticsTriggerRecords`, `TacticsRecordViews`; the decode: `TacticsPropertyValues`.

- Population: 1,644 template files (1,498 archived `.ent`, 39 `.chr`, 107 loose `.ent` of the 1.27 patch) are 1,537
  mounted paths, the 107 loose copies winning; 128 missions are 116 paths; the 116 hold 1,331 triggers. Records: 116
  `TMIS`, 1,331 `TTRG`, 531 `TACR` (class `Actor`), 39 `TCHR` (`<character>` files), 967 `TENT`. FormIDs are the 24-bit
  name hash of the mounted path (templates, domain 0x59; missions 0x58) or of path + name + occurrence of that name
  (triggers, 0x5A): no collision on retail; a collision steps to the next free index and the record says so in its
  last field (`IdCollidesWith`).
- ⚠ An actor template is `TACR`, never `TACT`: `TACT` is the plugin games' Talking Activator (Fallout 3 to Starfield),
  and tables keyed by the signature alone (the record tree's Talking Activators, `RecordKindNames`) would take a Tactics
  actor template for one. No Tactics signature is a plugin game's.
- ⚠ Editor IDs are the file stems and repeat: 172 of the 1,537 template records share one of 78 editor IDs ignoring
  case (`fire_steady_orange` five times, `cave` four). `show` by editor ID takes the first; the FormID names one. In
  the record tree 137 records in 62 groups repeat both the row's name (the `Display Name` key, or the editor ID when
  there is none) and the editor ID, so their rows cannot be told apart (look 114, T10: two `CORE_bdc` `bdc_01`, from
  `entities/actors/critters` and `entities/actors/dead`); in all 78 groups the last folder alone tells the paths apart
  (`TestOutput/matrix-plan-20261116/RECORDS-POLISH-TAC/measure`, m03).
- ⚠ Each record is drafted while its file is read and given its FormID once every key of its domain is known
  (`TacticsRecordIds.Stamp`); a draft holds copies only. Keeping the parsed worlds until then held all 116 inflated
  worlds at once: 207.8 MB, the largest 8.2 MB (mission23; m12).
- ⚠ A `.chr` is `<character>` v1, ONE FLAG BYTE (0 on 39 of 39; `FUN_005e92a0` takes the entity branch on 0), then a
  whole `<entity>` v2. Reading a type name straight after the `<character>` tag reads the flag as a length.
- ⚠⚠ The type name and the property NAMES follow the bit-31 string rule too. The 1.27 patch's loose
  `entities\items\Enhancers\{doctorsBag,fieldMedicKit,firstAidKit,paramedicsBag}.ent` write their type name
  (`SkillConsumable`) and the name `esbin` WIDE: an ASCII-only walk refuses exactly the four copies the game loads.
- ⚑ Codes 1 to 4 and 8 are the registration helpers' own arguments (base entity `FUN_005e3450`, light
  `FUN_0059c1c0`): flag `FUN_005f4760` passes 1, float `FUN_005f6010` 2, integer `FUN_005f7890` 3, string
  `FUN_005ed2d0` the code it is given (4 `Display Name`, `Item Type`, `Tag Name`, `EntPath`; 8 `Sprite`). The data fits
  each rule on every payload: 1 one byte, 2 and 3 four, 5 twelve (`Color1`/`Color2`, the color helper `FUN_0059d6d0`
  copies a three-dword default; three floats), 13 forty-eight (`frame`, by its size), 14 sixteen (`ImageRect`, the rect
  helper `FUN_005e8a20` copies a four-dword default; left <= right and top <= bottom on 1,470 of 1,470). Codes 9, 19,
  21 and 26 are length-prefixed text by the data alone. 18 is the qualified number `FUN_005ec730` tests (mode byte 0
  less than, 1 more than, 2 equal, then two shorts it draws a number between; 409 of 409 have mode 0 to 2 and equal
  shorts); 20 is two texts (549 of 549). 11 is a u32 length and a body: an `<esh>` block (41,919, all tiling; 4,325
  and 3,831 at the first two levels of the templates' own bags), nothing (34,333 empty bodies), or the binary `esbin`
  state (`<actor>` v1 to v4), kept raw. Code 6 (20 bytes: `Hair`, `Team`, `Base`, `Skin`; 790), 17 (2 bytes,
  `Player`) and 22 (5 bytes, an unnamed `Set Timer` property) are not read; a record shows such a payload as
  "Not decoded (type 6): " and its bytes.
- ⚠⚠ CODE 6 IS NOT AN 8-BIT RGB TRIPLE (look 114, T1; that folder's m01, m02, m04). The base entity (`FUN_005e3450`)
  registers four 20-byte fields through `FUN_005e89f0`, 20 bytes apart, named at 0x898310 `Base`, 0x898308 `Skin`,
  0x898300 `Hair` and 0x8A0028 `Team` (read off BOS.exe's .data: too short for the decompile's string list), after the
  sprite's sequence and animation integers and before `gsid` (0x8A3A64); bags store them in that order. Each default
  comes from `FUN_004695f0` (three dwords copied from 0x8BDE98..0x8BDEA0, then two zeros), and the property helper
  `FUN_005fec00` reads five 4-byte words (`FUN_006f1ab0`) and writes 20 bytes, its compare returning without a write
  when all five equal the default passed to it (17 retail payloads store five zeros, so whether that default is set at
  run time is not settled). Over the 1,537 mounted templates: 790 payloads, all 20 bytes (Hair 232, Team 212, Base 207,
  Skin 139; one in an embedded entity), 585 of them in Actor templates and 165 in Light ones. Read as five floats, every
  dword is finite and dwords 3 and 4 lie in [0, 1] on all 790, but the first three are whole n/255 values on 418 only:
  the 132 Light `Base` payloads hold (2.5, 2.5, 2.5, 0.40625, 0), others reach 4.898 or dip to -0.0098, and jimGrimm's
  `Skin` is (0.24299, 0.384615, 0.196746, 0.671429, 0.5) (its `Hair` 150, 110, 50 and `Team` 0, 35, 140 out of 255 ARE
  whole, which is what suggested an 8-bit color). Five spawn templates (`entities/misc/spawn*.ent`,
  `singleplayerspawn.ent`) store the fifth dword as 0x004DC656 in `Skin`, `Hair` and `Team`. The names are the sprite's
  four layer palettes (base, skin, hair, tcol; `FUN_0070b3a0`), so a per-layer recoloring (a float tint above 1
  included) is likely, but where the game applies the five values is not read: the records keep the bytes, "Not
  decoded".
- ⚠ A flag byte is not always 0 or 1: `Is RecruitMaster` stores 229 and `Is QuarterMaster` 255 on 17 templates each
  (11 other bytes elsewhere). How the game tests such a byte is not read: the record keeps the number.
- ⚑ A code 4 text can be a WHOLE ENTITY FILE: `Inventory`, `Attached`, `Hand1`, `Hand2`, `Armour`,
  `unarmedSlot1`/`2` and an inventory's `ILink0`..`ILinkN` hold `<entity>` + class + `<esh>` (3,464 in the templates,
  all tiling; 2,232 carry their own `EntPath`, 2,226 naming a template of the mount). Nesting reaches four levels.
  An inventory's bag is `IListSz` (an integer) and, in one loop of `FUN_005b4fa0`, per item `ILink%d` (the embedded
  entity) and `ILinkCnt%d` (an integer) before the item is added (`FUN_00421360`); that `ILinkCnt%d` is the item's
  count is read from the names and the loop, not from its use.
- The names stored are the registrations' own, so one record mixes spellings: the base entity registers
  `Next Engine Think` (`FUN_005e3450`, 0x8A3A50) and the AI class registers `nextEngineThink` (`FUN_00513730`,
  0x89EDCC), two properties of two classes that an `Attached` BaseAI puts in one actor's record (look 114, T2).
- Text payloads of length 0: 4,265 in the templates at every level (`Impact Sound FX` 2,208, `Item Type` 1,652,
  `Display Name` 256, `Impact Sound fx` 149), 769 of them in a bag's own properties. A record view leaves out a row or
  a list item with no value (`TestOutput/matrix-plan-20261116/RECORDS-POLISH-TAC/measure`, m03).
- ⚑ `EntPath` names a placed entity's template: 21,813 of the 29,060 entities of the 116 mounted missions carry one,
  21,721 name a template of the mount; of the 92 others, 47 name `entities/special/random/z27/z27_bunny.ent`, which no
  layer holds, and 6 an `f:/bos/core/...` path. ⚠ `FUN_005e5bf0` compares part of the path with `:/bos/core/`
  (0x898240) and cuts a lead off before it checks for `entities`, so the game may well open those six; which
  characters it compares and cuts is not settled (read the disassembly at 0x5e5c7a), and the records resolve a path
  only as stored.
- ⛔⛔ A TRIGGER'S FIRST STORED LIST IS ITS ACTIONS, the second its CONDITIONS. The writer `FUN_00679a60` writes the
  list at +0x11 first and +0x1d second; +0x1d is the list `FUN_00679c50` requires every member of to hold and
  `FUN_00679c90` fills with objects whose +0x14 answers false. The reader before TAC-RECORDS-2 had the names the
  other way round. Retail: first lists 3,495 objects of 50 classes (`Set Variable`, `End Mission`), second 1,669 of
  16 (`Always`, `Never`, `Variable`, `Can See`), no class in both, 143 triggers with neither. The stored fields between
  the name and the lists: the dword at +4 is 0x3F800000 on 1,292 and 0x40000000 on 39, +8 is 0, the byte at +0x25 is 0,
  the byte at +0xC is 1 on 98; the Edit Trigger menu names "Preserve" and "Blocking", not tied to a byte here.
- ⚑ +4 AND +8 ARE FLOATS (look 114, T12): the trigger's update `FUN_00679050`, when the runtime flag at +0x26 bit 0 is
  set and +8 is below the game clock (the float at `DAT_008bc564` + 0x2F7), sets +8 to +4 plus the clock and then tests
  the conditions; the reset `FUN_00679450` sets +4 to 1.0 and +8 to 0. So +4 is the interval between two checks of the
  conditions (1.0 on 1,292, 2.0 on 39, in the clock's unit, not stated anywhere) and +8 the clock time of the next
  check. The byte at +0xC: in `FUN_00679050` a trigger that has run (+0x2B above 0) with +0xC clear is not tested
  again, and with it set `FUN_006791d0` clears +0x25 and the run count after the actions so it can fire again
  (`FUN_00679250`/`FUN_00679260` get and set it). The record view shows +4 and +8 as "Check interval" and "Next check
  at", the floats; the fields keep the words (`Word1`, `Word2`).
- `Display Name` holds the key of the game's text tables, not the name shown: `name_doctorsBag` in
  `locale\game\items.txt` is "Doctor's Bag" (the game prefixes `name_` and `desc_`). The records do not look it up yet.

## Mission speech (TAC-SPEECH, 2026-12-01)

Read in BOS.exe and verified independently (`TestOutput/matrix-plan-20261116/TAC-SPEECH`, read/READ.md and
verify/VERIFY.md); the view: `TacticsSpeechInstall`, `TacticsMissionSpeech`, `TacticsDialogueView` (Explore > Data >
Dialogue), `dialogue tree` and `dialogue stats` on an install folder.

- A `<speech_node>` (`FUN_004ff080`) is a mode byte (0 Floating, 1 Windowed), a name, six rows of (key, event) and a
  default event: no speaker, sound, chance or condition. Version 2 reads a third string per row INTO the default field,
  so the last row's survives. All 1,248 retail nodes are version 3. `TacticsMissionWorld.SpeechNodes` keeps them.
- ⛔ NO PLAYER CHOICE EXISTS: the game picks ONE row at random among the rows whose key is non-empty and has a
  non-empty line; the speech window's buttons are DONE and three services. A Dialogue view of Tactics never offers a
  reply; the sequencing is trigger-built (a line posts an event, a `Speech Occured` trigger answers with `Set Click
  Speech`, `Force Speech` and so on), shown as data, with the classes of the trigger's other conditions (the event
  alone may not fire it; how the game combines them is not read).
- ⚠⚠ THE POSTED EVENT IS SLOT j's, j the chosen row's place among the rows with a line (`0x4fb236`, `0x4fb7c8`),
  else the default event; not the chosen row's own slot. Retail: 28 nodes shift, 0 rows post another event, so only a
  synthetic node can see it (`TacticsSpeechNode.PostedEvent`).
- Windowed: the speech window, voice `<speech file's folder>/<KEY>.mp3` (`<KEY>clean.mp3` under the language filter
  when held), logged in the Pip-Boy, the game paused until DONE. Floating: the line floats over the unit, never voiced
  (10 Floating rows have an mp3 beside them that never plays). An idle unit's `Random Speech` plays Floating nodes
  only, so the view names a Random Speech or Set Random Speech unit as a node's speaker only on a Floating node.
  `Force Speech` never waits, whatever its stored `blocking`.
- The dictionary (`FUN_007029d0`): `generic_mission.txt` first, then the mission's speech file; FIRST definition
  wins, silently; keys case-sensitive; `\n` escapes; ⚠ a RAW line break inside a value is DROPPED, not a space; a
  loose `core\locale` file wins over the archived copy. ⚠ Voice files match the key only ignoring case on 194 of 251
  (the archive device lowercases A to Z before its lookup, `FUN_0073d2a0`; the mount compares ignoring case).
- Units are named by their `Tag Name`, the name the triggers' unit selectors use (862 of 1,175 selectors equal a speech
  unit's Tag Name, none its Display Name, which is a text-table key: `CORE_QMOctavius` is `name_CORE_QMOctavius =
  {Quarter Master}` in `locale/game/characters.txt`; which text the window shows is not read, so the view keeps the
  Tag Name). The briefing is the first key in ordinal order holding `MISSION_` and `_BRIEF`. Templates carry no speech
  property: 0 Click Speech and 0 Random Speech in the 1,537 mounted templates (TAC-SPEAKER-PICTURE read, p25), so only
  placed units and trigger actions name nodes.
- Speaker portrait (TAC-SPEAKER-PICTURE, 2026-12-02; `TestOutput/matrix-plan-20261116/TAC-SPEAKER-PICTURE`): only
  the speech window (`WSpeech`, `FUN_004cf4b0`) of a Windowed node holds a portrait (`WPortrait`, 75 x 100 at
  (145, 12) of the 1,024 x 128 window); Floating lines, the briefing, world texts and debriefs show none. The picture
  is `gui/char/` + the speaking unit's `Display Name` KEY (entity +0x152, `FUN_004bc020`), never its Tag Name or
  customName, opened as stored, then `.zar`, then `.png` (`0x6d35d0`); no file leaves the box empty. One still
  image per line, 1:1, every palette color multiplied by T = 0.75 x `color_consoleGreen` (60, 248, 0)/255 + 0.25 x
  white = (0.4265, 0.9794, 0.25) and truncated (`FUN_00708e70`): the files are gray, the game shows them GREEN.
  Steam: 315 of the 356 Windowed rows with a line have a speaker with a picture (108 pictures, 33 missions; 102 rows
  only ignoring case). The view: `TacticsUnitDisplayNames`, `TacticsSpeakerPortrait`, `TacticsDialogueSpeaker` (the
  speaker box, with the row's voice; enlarged by 3 whole pixels, ours).
- Census (Steam): 116 missions mounted, 55 with speech; 1,248 nodes (941 Floating, 307 Windowed); 4,333 keyed rows
  (the editor's 3,155 `None` slots aside), 3,959 with a line, 374 never chosen; 408 Windowed rows, 251 with a voice
  file; 25 briefings. Pinned by `TacticsDialogueViewRetailTests`.
- Not done: the language filter's voice in the speaker box (it plays the plain file), a `.png` portrait (none
  retail; how the game tints one is not read), the speaker's on-screen name, the world text title fallback's case,
  the unit state tests before a play, the order the game shows world texts and debrief texts in (the view lists them
  in stored trigger and action order; the debriefing window's order, firing order or each action's `Position`, is
  not read).
