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
