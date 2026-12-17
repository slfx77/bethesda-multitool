# The Elder Scrolls: Arena

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## Merchant and artifact-informant dialogue

ACD.EXE v1.07 selects EQUIP, MUGUILD, TAVERN, SELLING, ARTFACT1 and ARTFACT2 in that order. Each DAT holds NUL-terminated DOS text. For the four shop tables the row is `situation * 15 + band * 3 + variant` (1194:8432–8465). For the two informant tables it is `artifact * 15 + situation * 3 + variant` (1194:840B–8430). At situation 1 the informant always selects variant 0. The other two slots contain a literal `!` on both releases. The 30 literal `?` entries in MUGUILD occupy selectable slots. The v1.04 floppy installer and v1.07 CD contain identical copies of these six tables. Town directions, rumors and work use separate dialogue.

## Town conversation: Who are you?, Where is... and Rumors (2026-12-17)

The street menu ("ASK ABOUT ?", 2194:DE9A) and the tavern keeper's Rumors (2194:E3F7, menu DGROUP:7277) answer with
TEMPLATE.DAT entries chosen by ACD.EXE v1.07 (read at 2194:DD00..E7FD; ArenaTownTalk lists them in menu order). The game
shows one `&`-terminated variant at random (0000:6EEA); text after the last `&` is never shown. TEMPLATE.DAT is
byte-identical on the CD, Steam and the v1.04 floppy (SHA-256 dae070ed...); only ACD.EXE's routing was read.

- **Who are you?** A person with an occupation (person byte >= 0xC0) answers #0100 the first time and #0115 after. Any
  other person's kind (16 entries at DGROUP:C944) gives cx from DGROUP:84E4: #0102 + cx the first time, #0117 + cx after
  (the game marks the BLOCK the person stands on), one less for the courtesan (cx 0) asked by a female player character
  ([01AB]). No kind gives cx 11 or 12: #0113, #0114, #0128 and #0129 (street cleaner, slaver) are never chosen.
- **Where is...** Distance in blocks is max(|dx|, |dy|) + min / 4 (2194:E702). In a city #0261 under 16 (the place is
  marked on the map), #0260 at 16 or more; outside a city the nearest inn, temple or dungeon is always #0260
  (217B:0682). Inside a building ([05E6] = 4), outside a city for a city's place and when nothing is found the game
  answers with a line of ACD.EXE, not TEMPLATE.DAT. #0259 is never chosen.
- **Rumors (street).** The Rumor Type menu comes first; pending palace news ([0F3E] bits 6 and 7) then answers either
  type: #0161 + job, job 0 #0168. General: #0159 for a person marked as having nothing to tell, #0185 when rand() % 100
  > min(2 x level, 20) ([01AA] is level - 1), else the next artifact's rumor #0204 + [0FDD] (#0159 when none is left).
  Work: #0160 for a person marked as knowing no work, or no open job; else by the nearest open job (four records at
  0DCA): #0191 + kind within 40 blocks, #0187 + kind within 80, #0186 beyond; kinds delivery, retrieval, protection,
  escort.
- **The tavern keeper's Rumors.** General: #0159 when the low byte of (game minutes [05CC] + player X) / 8 has an odd
  number of set bits; else the pending palace news #0161 + job (then forgotten: job 0 asks #0161, which TEMPLATE.DAT
  does not hold) or #0185. Work: #0197 + job for the first open palace job of four (0E6E), else #0196.
- "I don't deal in rumors..." (2194:E370) has no reference in the code.

## TEMPLATE.DAT % codes (2026-12-17)

ACD.EXE v1.07's template expander (image 2DA2:000A; Ghidra 3DA2:000A) replaces each % code of a TEMPLATE.DAT text with
the text of a routine, then scans again from the '%', so codes in that text expand too. It matches a code in 26 lists,
one per first letter (letter table at image 3276:7686; entries of four bytes: second letter, third letter or 0, the
routine's offset; each list starts with the letter alone and ends with a catch-all, second letter 0xFF). The town
conversation (2194:A643) and the informants (1194:84B3) go through it; the shops do not (1194:84F1 rewrites %n, %c,
%mm and %i, then sprintf). ArenaTemplateCodes holds the 124 entries and labels each of the 76 routines they name (65
used by TEMPLATE.DAT; every routine read, AR-TEMPLATE-CODES/read/CODES-draft.md): an ATPL record lists each code with
what it stands for, a Dialogue "Template code" row reads "code: meaning". The matcher (2DA2:00EC..0178):

- A following character is a letter only from 'a' to 'y': 'z' ends a code. With no second letter the list's first entry
  is taken, so %g2 is %g and %cn2 is %cn: the routine reads the digit (%g2 him, her or it; %g3 his, her or its; %cn2
  the nearest place of the same kind).
- With no third letter the FIRST entry whose second letter matches is taken, whatever its third: "%ta gold" is %tan,
  the quest dungeon's name. A third letter must match, else the search goes on (%nhd passes %nh); a fourth is never
  read.
- The catch-all takes every following letter from 'a' to 'z'. Its routine (103C) writes no text and ends the span one
  character early: a letter alone that is no code loses only its '%' ("%s" shows "s"), an unknown run loses its '%'
  and all its letters.
- The repair talk never reaches the expander. #1419 to #1421 are printf texts (2194:C8FB..C9A2): %s the item's name,
  %u the days left (#1420) or hours left (#1421, under 1440 minutes). For #1424 to #1426, 2194:CCFD turns %a into the
  cost, %t into the days and %i into the item's name, then sprintf.

TEMPLATE.DAT holds 73 distinct codes in 3,475 uses. ArenaTemplateCodesRetailTests compares the 124 entries with the CD's
and Steam's ACD.EXE (Steam's A.EXE v1.06 holds the same lists, every routine 4 lower; the control, the same walk 4 bytes
off, fails) and resolves every code of the file as an independent Python reader of the unpacked program does
(AR-TEMPLATE-CODES/oracle/ar_template_codes.py). The v1.04 floppy's A.EXE (Disk 8) holds the same 124 entries at
3180:767B, its routines in segment 2B88, and four of them have other lengths (read outside the app:
AR-FLOPPY-CODES/read; ArenaTemplateCodesRetailTests checks the entries and the lengths). %amn (01FD) seeds both picks
with dword [0FAC] (v1.07's [0FDE]) alone, where v1.07 adds the clock [05CC]: v1.04's map name of the dungeon does not
change with the time. %de (0440) gives v1.07's day: DX is cleared before the record lookup, which keeps it (v1.07 clears
it again). %du and %ti (0582) clear only DX before their 32-bit divide, where v1.07 clears EDX: the same days while
EDX's upper half is 0. %nhd (08E5) leaves its product's high word there, but #0185, its only use, holds no %du or %ti
after it; what the rest of the program leaves in EDX was not read. %tl (0EAB) gives kind 6 always the dungeon kind 6,
"Crypt" (v1.04 holds no "the Palace"); kind 7 is "%dnl " as in v1.07. The labels BMT shows hold for both.

## Notes that opened the group "Archive commands"

```text
#   Arena v1.04 FLOPPY INSTALLER ("Bethesda Softworks Install Utility V2.31"): open it by ARENA.H1
#   or ARENA.1 — the reader finds the other volumes beside the anchor and, only on a miss, in the
#   sibling directories of the anchor's parent, so a one-directory-per-disk image dump works.
#   ARENA.H1..Hn are ONE 96-byte-record directory (byte 0 = 0x08 dir / 0x02 file, +1 a 13-byte
#   NUL-padded name, +14 a 13-byte parent name, +27..+91 zero, +92 an LE u32 size) whose 106 file
#   sizes sum to 20,513,662 == the LE u32 in ARENA.TDS EXACTLY; ARENA.1..n concatenate into ONE
#   11,083,470-byte stream of [u16 clen][u16 ulen] + LZHUF blocks (the repo's LzhufCodec, a FRESH
#   tree and window per block). ⚠ clen COUNTS the ulen word — stride clen+2, NOT clen+4. ⚠ clen ==
#   0xFFFF = 10,000 STORED bytes with NO ulen word (42 blocks). ⚠ a file whose size is a multiple of
#   10,000 ends with an EMPTY block (clen 3 or 4, ulen 0) carrying the encoder's flush. 2,115 blocks
#   (2,069 + 42 + 4) tile the stream exactly and no block straddles a disk boundary; 106/106 files
#   extract, 97 byte-identical to the retail install. ⚠ `archive info` reports the RELEASE's
#   11,093,746 bytes (directory + data + TDS) via IArchiveBackend.ContainerSizeBytes, not the
#   8,160-byte ARENA.H1 the file system sees — a multi-file family must override that or it prints
#   the anchor.
#   The floppy IMAGES open too (`6f5e16dca`): Disk 1's .ima opens as this installer, its volumes read from the
#   .ima files beside it (archives-and-disc-images.md, FAT12 floppy images).
```

## Notes that followed `sprite info` in the command list

```text
#   ⚑⚑ Arena GHOSTS/WRAITHS (GHOST1-6/WRAITH1-6.CFA, ArenaLightLevelTexels; READ + EMULATED, verifier binding,
#     TestOutput/arena-sprite-palettes-re-20261016-verify/VERDICT.txt): texel t applies light-table ROW t to the pixel
#     behind (0000:9546: out = LT[t*256 + bg], 66,592/66,592 px of real frames); 13 = the fog silhouette (16 zeros,
#     240 x 0x70 as 0000:AAA2 builds it at level load; ALL 256 x the fog color after a rebuild, which happens always in
#     fog (0x64) and outdoors once the clock leaves full day: ArenaDrawTableState.Rebuilt); 14/15 = 0x9E/0x9E ghost,
#     0x9E/0x9F wraith. ⛔ NOT row t - 1 (OpenTESArena's, and BMT's until 2026-10-19: 42,303 of 66,592 px; it is a
#     translucent FLAT's row, F bit 4, unused in retail). The preview has no backdrop, so it draws black at
#     ShadeAlpha[t] and 13 as opaque 0x70 (stated fallback, wrong for FOG.LGT, whose rows lighten); BuildDrawTable +
#     Composite give exact indices over a backdrop.
#   ⚑ Arena SUN.IMG / MOON01-02.DFA / STAR1-8.IMG ARE drawn (sky pass 0000:E41A, clear weather, plain blits, no light
#     row, no remap). The moons' index 4 (62% / 70% of their pixels) is a SKY DAC entry: the preview draws it as
#     DAYTIME.COL's night window (ArenaSkySprites: stored (0, 0, 34) = DAC 6-bit (0, 0, 8), which the verdict promotes
#     to (0, 0, 32); BMT draws every .COL as stored), never PAL.COL red.
#     ⛔ In play moon 2 never draws from its own frame (0000:E6CB decodes it to 0xCCAE, the pointer's address; all three builds) and moon 1 only when its top-left x is not negative: the Arena exterior sky entry under `classic map`.
```

## Notes that followed `audio info` in the command list

```text
#   Arena .VOC (8-bit PCM; rate = 1000000/(256-timeConstant)).

#   Arena .XMI/.XFM (XMIDI) -> standard MIDI: 33 of each in GLOBAL.BSA, plus loose WINGAME.XFM;
#     General-MIDI and FM-synth arrangements retain separate _xmi/_xfm output stems. FORM/XDIR + CAT/XMID +
#     FORM/XMID with TIMB + EVNT. The AIL 2 driver was read and independently emulated (2026-10-16;
#     docs/formats/arena-xmidi-playback-20261016.md). One tick is FIXED 1/120 s: emit division 60 and ONE tempo
#     500,000 us/quarter, demote source FF 51 to text. The former instruction to pass source tempos through was
#     WRONG: they rescale only the driver's beat counter. Delay bytes each cost max(value, 1) ticks; 8n/9n notes
#     release after max(duration, 1), as 8n note 00. The 32-slot queue and four FOR slots follow the driver.
#     FOR CC116 count 0 loops forever; counted FOR c plays c passes; NEXT CC117 below 64 does NOTHING, not BREAK.
#     A jump resumes after the FOR, so earlier events on its tick play once. Default audio decode is --loop once:
#     intro + one pass, pending notes released even after NEXT. --loop passes:K (1..1000), markers (once +
#     loopStart/loopEnd), or stream (stored events, raw FOR/NEXT controllers) explicitly select another export.
#     A marker player must honor EVENT order: looping to the tick replays events ahead of FOR. FM synthesis and
#     game arrangement selection are not implemented. Bounded input/output expansion is refused cleanly.
#     Explore > Assets PLAYS an .XMI (XmidiMusicPreview): once through, the driver's channel messages at their ticks
#     on the General MIDI bank and renderer of Daggerfall's songs, after the volume ACD.EXE sets before it starts a
#     song: a loop over channels 1 to 16 puts controller 7 at 127 (v1.07, 0x2FB61 to 0x2FB7F in the unpacked program;
#     the player's volume setting, 0 to 100 at [0D3A], is sent after the start and is not applied here). Extract > WAV
#     writes that render; MIDI stays the conversion above. An .XFM is listed and not played: it is written for an FM
#     card.
#     The longest song runs 195 seconds (SHEET.XMI; 251 in the October 1995 Daggerfall demo, WALKING.XMI).
#     StandardMidiWriterArenaRetailTests compares the messages the synthesizer is sent for the 33 songs with the
#     verified driver schedule.
#   audio info distinguishes stored length/duration, notes end, structural loops and the once-through export end.
#     SUNNYDAY.XMI stores 1,199,309 ticks but default export ends at 5,789 (48.242 s); the 1,193,520-tick tail is
#     unreachable in the game. OVERSNOW.XMI's first NEXT is 9,779, its last pending release 9,792. The CD's 107
#     sequences include demos (not driver-verified games); the binding driver corpus is 67 Arena files.
```

## Notes that followed `classic exe` in the command list

```text
#   Retail A.EXE: 174,021 -> 304,624 bytes. Holds province/race names, item + city tables.
#   Arena saves (`Core/Formats/Arena/ArenaSaveGame` + `ArenaSaveEngine`; read by `save decode`, `save report` and
#     Explore's Saved games, and `save report` writes the screenshot block as screenshot.png through the stored
#     palette, 2026-12-17; fixtures are the
#     real SAVEGAME/SAVEENGN.00/.01/.02 in the data root — one playthrough, .00/.01 in START.MIF, .02 in MAGE6.MIF).
#     SAVEGAME.NN = 166,631 B of six PLAINTEXT blocks tiling exactly, each anchored by an EXTERNAL oracle:
#     0x00000 64,000 screenshot (320x200 8-bit, the save-slot menu; retail P1.IMG at rows 147-199 at 94.298%) ·
#     0x0FA00 768 palette == PAL.COL[8..776] >> 2 on 768/768 (6-bit; promote << 2, 0x3F -> 0xFC) · 0x0FD00 3,559
#     state (raw residual; known: level name 0x1048C 33 B NUL-TERMINATED WITH RESIDUE — .02 reads
#     `level1\0evel 1\0`, read to the first NUL, never trim; .INF 0x104AD 13 B; 64 x 0xFF at 0x104BA; a VERBATIM
#     61-byte MHDR payload at 0x1053A parsed via ArenaMifFile; .MIF name 0x10577) · 0x10AE7 MAP1 + 0x18AE7 FLOR
#     planes (128x128 u16 LE, 256-byte pitch, ODD offsets — cells 50..127 read 0xE000 9,984/9,984 there and
#     9,984 exceptions one byte later; fills 0xE000 / 0x0000; live = MHDR width x depth, 50x50/50x50/25x25) ·
#     0x20AE7 32,768 raw DOS memory 0x0000-0x7FFF (RawMemoryImage, unparsed). Oracle: .02 == MAGE6.MIF L0
#     625/625 on BOTH planes; .00 == START.MIF L0 FLOR 2,499/2,500, MAP1 2,419/2,500 (transposed: 525/1,545).
#     ⚠ The 81 MAP1 deltas are all on 0x8000-flag cells but are NOT "door toggles preserving the low byte":
#     41 gained bit 0x0200 with the low byte kept, 31 cleared to 0, 9 appeared from 0 — a per-delta assertion of
#     the first reading failed on cell 302. ⚠ START.MIF is ONLY loose, MAGE6.MIF ONLY in GLOBAL.BSA.
#     ⛔ NOT XOR-encrypted — refuted by the external oracles above, NOT by a key scan (the k=1..512 scan cannot
#     recover a planted key on the dense regions); Arena's .INF cipher (ArenaInfFile) is unrelated.
#     SAVEENGN.NN (17,983 B): 3,664-byte head + 1,054-byte records, 13 whole slots + 617-byte zero tail;
#     populated = the 8 bytes at +40 == +48 AND non-zero (⚠ the equality alone fires 11,668x) — a whole-file
#     scan returns exactly 3,664 + k*1,054, k=0..5, in every retail file; .02's slots 6/7 hold one non-zero byte
#     each and are NOT populated. No count field, no creature ids, no 40x19 sub-array, head meaning unknown:
#     head/records/tail are raw bytes.
```

## Notes that followed `classic map` in the command list

```text
classic map export <file> -o <dir>         # Arena: textured top view PNG (below); other formats: layers (--scale px/voxel)

#   Arena .MIF (LZHUF layers) and .RMD (word-RLE wilderness chunks); -e reads from GLOBAL.BSA.
#   ⚑ Arena orientation READ from ACD/A.EXE (2026-10-07, v1.04/1.06/1.07): column = x>>7 runs EAST to WEST, row = z>>7 NORTH to SOUTH; heading 0 S / 0x80 W / 0x100 N / 0x180 E, clockwise; 3D view proper, so the ArenaYFlip GLB is not mirrored; the sun rises in compass-WEST. docs/formats/arena-orientation-20261007.md
#   ⚑ Arena FLATS READ from ACD.EXE (2026-10-09, investigator + verifier, TestOutput/arena-flats-re-20261009{,-verify}/REPORT.md, verifier binding): MAP1 (w>>12)==8 without bit 0x0200 = flat w & 0xFF; low bytes in ITEM[32..81] become entities (unset 0xFF slots match); FLOR low byte n = flat n-1 on a MAP1 block's top, n off a block; FLOR n itself in ITEM[32..95] is deleted (0000:47D7). Anchor = voxel centre, bottom edge at -base + Y; one texel = one unit, x4 F bit 2, x2 F bit 6 on .IMG only; camera-plane billboard; index 0 transparent; .DFA frame = (counter mod 256) mod n. ⛔ "snow deletes items 17-20, 29" is refuted. 9,353 drawn in the 271 INFO levels. BMT: ArenaFlatRules + ArenaSceneFlats (day, clear; frame 0).
#   ⚑ Arena CHASMS READ from ACD.EXE (2026-10-09, investigator + verifier, TestOutput/arena-chasm-re-20261009{,-verify}): the game draws NO water or lava surface. Each frame 0000:DEA8 copies one 320x100 frame of the LOOSE WATERANI.RCI/LAVAANI.RCI (5 raw frames) from the horizon row down as a screen-space background (water in every exterior, 0000:A483), the floor caster skips chasm cells, and a dry pit shows a flat PAL.COL 0x70 fill. *DRYCHASM/*WETCHASM/*LAVACHASM (the file on the NEXT line) texture ONLY the pit walls: the NON-chasm neighbours' faces into the pit (none between two chasm cells), +2 above to 98 below the floor whatever *CEILING, row 0 at the top, index 0 SKIPPED in interiors and the wilderness and DRAWN in cities (BA7F).
#   BMT (ArenaChasmSurfaces, a stated approximation): walls opaque down to the water line 100*R0/64-2, R0 = the first texel row holding ANY index 0 (WCAS/WATER family 27.6875, every lava texture 32.375, rivers 8.9375, PIT/SEAWALL 98) and 98 for dry pits and EVERY city chasm; one unlit quad there of rows 36..72 of frame 0, world-space, mirrored repeat (the 2D map averages the same rows); dry pits closed by an unlit 0x70 quad at -98. ⛔ OpenTESArena's -83 surface (its "guess-and-checked value") is gone: -25/-50/-10 (swimming) and -80 (dry) are ACD.EXE's EYE targets (FA06..FA5F), used only by the walk collision, which keeps a swimming eye 2 above the drawn water (a river's 8.9375 is above the game's -10 eye).
#   ⚑ Arena TEXTURES + PLATFORMS READ from ACD.EXE (2026-10-09, investigator + verifier, docs/formats/arena-texture-directions-20261009.md): every .INF chunk is stored TRANSPOSED (0000:B15B); image column 0 at a wall face's left edge seen from outside; an edge plate keys u on the dispatcher's row-pass face, so its N/W/E outward sides read MIRRORED as in the game (N inner side: BMT keeps the rows-south view, owner ruling 2026-10-14); a closed door is the voxel's FOUR wall faces (no plate); floors, ceilings and platform undersides lay rows WEST + columns SOUTH from the NE corner, caps (platform tops, block and MAP2 caps) rows west + columns NORTH from the SE corner; a platform side shows 4(t+1) rows ending at 64 - offset (8h / city 0,16,32,48,36,8,44,16 / wilderness (8h+4)&63), never scaled, the window unclamped; the underside is *BOXCAP two units above the bottom; MAP2 outdoors only, 99-unit storeys, low & 0x3F; texel 0 is see-through where BA7F != 0 (0x9 walls, edges, doors, platform sides: the assembly's keyed records 0x4000 + slot, a masked material). Platform words as loaded: wilderness (w x 192) >> 8, every *CEILING line's second number n >= 32 then (w x n) >> 8 in turn, in EVERY world (heights too; B7b), thickness word 24 + t in interiors AND cities, 40 + t in the wilderness. A solid word has its WHOLE low and high bytes equal (19 retail words differ from a 7-bit compare). ⛔ The OpenTESArena-derived rules drew floors turned 90 degrees, doors as a mid-voxel plate, banner text backwards on edges and city/wilderness platforms at the wrong size.
#   ⚑ Arena UNDEFINED ROOF CAPS (`d13db12b8`, owner ruling 2026-10-27; docs/formats/arena-texture-directions-20261009.md): *TOP 0 (91 of 93 retail .INFs; "*TOP 0" in the other two) makes ACD.EXE decrement texture id 0 to FFFF before its page division (B2EC) and its page selector reject the result without remapping (5C8A), so a cap draws whatever page was mapped last (seen as roof fragments of unrelated textures in a DOSBox run). BMT keeps the MAP1 wall and terminal MAP2 cap geometry and draws such a cap opaque, unlit SOLID BLACK (until then: the voxel's own wall texture), a stated presentation choice, never claimed as the game's surface; *BOXCAP platform tops and interior ceilings keep their own materials.
#   ⚑ Arena WALK + *CEILING READ from ACD.EXE (2026-10-10, B7b, investigator + verifier, TestOutput/arena-light-walk-re-20261010{,-verify}, verifier binding; docs/formats/arena-light-and-walk-20261010.md): *CEILING runs on EVERY line in file order (0000:EF7A): the LAST line's first number > 32 is the wall height D80C (else 100), its third number != 0 the fog-interior flag (FogInterior, was OutdoorDungeon), every second number >= 32 scales the platform words in turn and nothing undoes it, the ceiling texture is the one loaded after the LAST line. ⛔ BMT kept the first @FLOORS entry's directive: RD1.INF ends at 100 WITH its 282 scale (RANDOM1's 132 platforms move), RD2.INF at 100 not 120. The number reader 0000:F06B runs on into the next line after a one-number line. Walk (FB81/F697/F73B; masks 2026-10-13, TestOutput/arena-walk-masks-re-20261013{,-verify}, verifier binding, docs/formats/arena-walk-masks-20261013.md): each voxel stamps its mask into a 16 x 16 grid of 8-unit NATIVE cells shifted 11 (walls, 0x9 without bit 0x100, 0xA with it and blocking platforms Full, the 40/41-unit square; 0xD bands |cx-cz| <= 3 / |cx+cz-15| <= 3; collider flats (F bit 0, not an entity) the 40-cell diamond; doors passable, a stated choice: BMT has no click verb), below eye 60 FLOR instead (non-chasm Full, MAP1 ignored: a swimmer stays in its pool, swims under walls and climbs out facing an edge within [-16, +15] of 512), the stale target held per walker (E8BC, through Shared's walker state, `b3336942`; a fresh walker 0; a non-zero word with equal bytes gives 60 whatever bit 15, F9F0), the climb tested against the view heading and rising 6 a frame in place (F478's zero test holds a pure z climb in its clamp frame), then 6 frames of hover; no jump below 60, over an air chasm (the voxel the frame started in, [CB90]) or in the hover; a platform is walked under only when its bottom is ABOVE the eye, else blocked when top + 60 >= D80C or top + 60 - eye > 48; the wilderness (kind Wilderness) skips both, a step of 108; the step is instant. The start pose never opens in water (owner ruling 2026-10-14): IsOpen excludes chasms and a start point in a chasm opens at the nearest open voxel; ACD.EXE copies MHDR start point 0 untested (0000:E90B), no retail start is in one. Census = the verifier's C8 (945 interior / 389 wilderness platforms BMT's step 32 blocked). Motion is stated (ArenaWalkMotion: 364/s = 20 a frame at the INFERRED 18.2 Hz cap, gravity 1,300 fitted to the doubling fall, apex 30, no headroom). Lighting (octagonal distance, two row functions, LGT tables, fog interiors' floors at 320 / walls at 640): drawn since `c5ccfcdfc` (palette light Stage A; the Arena LIGHT line below).
#   ⚑⚑ Arena EXTERIOR SKY READ + EMULATED from ACD.EXE (2026-10-27, investigator + binding verifier, `f02aba4fe`; the design's rule equals ACD.EXE's own frame on 57 of 57 states, every pixel of rows 0..145, 21 near misses each failing; docs/formats/arena-acd-exe-exterior-sky-20261026.md; `ArenaSkyBackground`): every exterior frame 0000:D4B4 draws, before the floor and the scene, a WATERANI.RCI frame (D813 mod 5) on rows 73..145 (DEA8; CB5B = 1 at exterior entry, A4BA), the sky fill on rows 0..72 (table row 27 + y of DITHER.IMG before CCFE 0x200, DITHER2.IMG after, column x & 7), then in clear weather (BB09 0) the 40 stars (seed DGROUP:CB6E, drawn only where strip entry k + p is dark, p the index already under the anchor), the sun (0x100 <= CCFE < 0x300), moon 1 (top-left x >= 0), then the hook: the volcano (Morrowind; VOLCANO2 when max + min / 4 of the distances to (132, 52) is below 150, else VOLCANO3), the clouds (clear only) and 2..5 horizon images from the location's +0x34 seed (High Rock's is 0). DAC 1..8 = DAYTIME.COL (clear) or DREARY.COL entries k..k+7, k = (CCFE - 0x100) >> 1 by day, else 0. Fixed point over the 640-word sine table DGROUP:B03C (no formula reproduces it: read from the executable, `ArenaSkyTables`, offsets measured in all three builds). ⛔ MOON 2 IS NEVER DRAWN FROM ITS FRAME (E6CB decodes it to 0xCCAE, the pointer's address; all three builds). ⛔ VOLCANO3.IMG keeps its header flags (no OR 0x800, 292B:0278): transparent only because the retail file sets 0x800. Fog by day: rows 0..72 one index, 0x64. ⚠ The dawn, dusk and night remaps of the horizon images, clouds and water read the light table the game holds, [CCC2] (2294:032E): FOG.LGT's rows while fog holds, so BMT refuses fog outside full day (not emulated). BMT draws it on the scenes of generated cities and their wilderness windows (a window keeps its city's record): the steady state at 12:00 of the new game's first day (minute 346,320), clear (owner decision O1, 2026-10-27), still (water and VOLCANO2 frame 0), screen-anchored at the viewport (fy = Hi / 147 with Hi the image height, capped at 4,096; fx = 5 fy / 6; floor divisions; the 320 x 147 frame in 5 x 6 blocks at 1600 x 882), the band kept on the lens's horizon when pitched (S = round(M22 tan(pitch) Hi / 2)); a star whose dark test passes strip entry 263 is not drawn (BMT's rule; the game reads heap bytes there); map levels and chunks opened by file carry no location and get no sky, and interiors keep the viewer's clear (the Inspection's Background line says why). Not drawn: rain, snow, lightning, the thick-fog pass. The scene's lighting and its textures' DAC 1..8 and 0x71 are drawn by Shared's palette light programs since `c5ccfcdfc` (the next line), at the sky's own moment. A.EXE v1.06 and v1.04: the tables at their own offsets and the v1.07 rule (re-24's signatures, not emulated; the summary says so).
#   ⚑ Arena LIGHT drawn (`c5ccfcdfc`, palette light Stage A; docs/formats/arena-light-and-walk-20261010.md section 1,
#   read and emulated): a source opened over a palette light registry (Explore > Maps, a capture:
#   ClassicWorldSource.PaletteLights) reads each one-level document with a light request (ArenaSceneLightRequest;
#   ArenaWorldSource.AttachPaletteLights) and ArenaSceneReading draws ACD.EXE's light by Shared palette light programs
#   (ArenaScenePaletteLight): walls, doors, transparent walls, platform sides, MAP2 storeys, edge plates and diagonals
#   by the wall function at their vertices (OctagonalStepRow, T C8E7, U C8E9, B BB02, Vertex, screen-linear), the inner
#   side from an Int32 x 2 Vertex stream bmt.arena.inner-side (face code N 0 / W 1 / S 2 / E 3 and its plane in native
#   units, -1 for plates and diagonals; SA-8: every assembly quad owns its four vertices, so the stream adds NO vertex);
#   floors, the interior ceiling and platform undersides by the floor function per pixel (OctagonalRampRow I0 13, S 13,
#   T C8E7); flats Instance at the node origin through DGROUP:CCC2 (the route reads the three original-camera members),
#   F bit 3 raw; caps raw; BMT's water and lava quads one Constant row 3C87 >> 8 outdoors at night, dawn and dusk, else
#   raw; the dry fill and the undefined roof caps (d13db12b8) keep their unlit 0x70 and black. Tables: rows 0..12 the
#   LGT, 13..15 C3C6 (0x70, 0x64 in fog); the flats' 13 and 14 the level-load silhouette (16 zeros; an interior's
#   Assumed: entered fresh, clear, by day) or the rebuilt one; PAL.COL with the moment's 0x71 and 1..8. Lights: the
#   player's at the eye (320; fog 640 in the wall pass, a fog interior's floor pass 320), MAP1 0x80xx flats' S: (S << 8)
#   and lit city lamps (0x380 for a stored 0x801D or 0x801E in a city exterior: 2294:02B4 swaps every 0x801E back at
#   night), each shrunk to five eighths, within 2,048 of the eye (strict). States: an interior's own (14 / 13, BB02 8; a
#   fog interior FOG.LGT, no level light); an exterior's from the sky it shows (ArenaPaletteLightEnvironment.Moment over
#   ArenaSkyRenderer: one clock): clear full day RAW with the sky's black 0x71 and day blue 1..8 (so the default noon
#   city draws as before but for those entries), fog by day FOG.LGT 640, night 14 / 13 lamps lit water row 10, dawn /
#   dusk the ramp (n, C8E7 = n + max(n / 2 - 1, 0), C8E9 = max(C8E7 - 1, 0)); an exterior opened by file (no location)
#   keeps the viewer's light, with the reason. The model is checked (ScenePaletteLightValidation.CheckDocument) before
#   its environment is published; any failure (no LGT, no PAL.COL, a legacy copy over the texture or flat pixel budget,
#   which charge each copy and its index image) reads again unlit (diagnostic and native row bmt.arena.palette-light,
#   drawn false with the reason); the Inspection's Lighting line reads that row from the model returned. Approximations
#   (native row bmt.arena.palette-light): walls interpolated in screen space (no column walk, no near-wall
#   checkerboard), floors per pixel (the game's nine knots: 92.4% / 99.8%), level lights selected at the current eye
#   (rebuild key Open), no Light effect or projectile light, pit walls the wall function over the floor pass (Open),
#   undersides the floor function (Inferred), interiors keep PAL.COL's 1..8 and 0x71 (Open), lamps' sprites stay in the
#   day state. Not drawn: the interior horizon band, the thick-fog pass, the ghosts' destination blend. Unattached
#   readers (Assets, `scene info`, `classic level export`, `classic mesh export`, the top view of an unattached source)
#   are unchanged. Since `1ff9b2dd2` `scene convert` (default `--light game`; `--light none` reads as before) bakes a
#   one-level interior through Shared's static bake (ScenePaletteLightBake at Static) in D1 look (a), which in an
#   ordinary interior equals the unlit colors and shows no torch (NORMAL.LGT row 0 is the identity; FOG.LGT row 0 in a
#   fog interior), pending the owner's D1; an exterior file, a wilderness chunk or a map of several levels stays raw
#   with a not-applied row: docs/formats/classic-export-light-20261111.md. Against a v1 capture receipt the gate entry
#   arena-start refuses with category `lighting` until a new baseline is accepted. Not yet checked in the GUI.
#   ⚑ Arena RANDOM DUNGEONS READ from ACD.EXE (2026-10-12, investigator + verifier, verifier binding; docs/formats/arena-random-dungeons-20261012.md; `ArenaRandomDungeonGenerator`): named = CITYDATA locals 34..47 of provinces 0..7 (112), seed 1194:3B0C = NOT(ROL32(x | y << 16 with the province added to the LOW BYTE without carry, 5)) (⚠ the <digits>.MIF oracle cannot see the carry, only emulation does); wilderness = the door flat ITEM[15] (MAP1 0x8025, once each in WILD010/017/049), seed = the city record's +0x34 + ((((wy << 6) & 0xFFFF) + wx) & 0xFFFF), window (cx - (lx < 32), cy - (ly < 32)), -1 on the west/north edge (reachability open). RNG state *= 0x006D002D, next = state >> 16; N = 1 + next % 2 (4 for the active quest target), base = the state after that draw; stairs row first, redrawn until different, [p0, p1, p1, ..., pN]; level L reseeds base + L: tileset (next & 3) * 8, chunks ROW-major (next & 7) + tileset from RANDOM1.MIF, MAP1/FLOR verbatim, TARG + the chunk offset (a chunk past 64 adds none), TRIG/LOCK NOT offset (a game quirk), up 0x1D1D, down 0x1C1C except the last level, ring 0x7800, no MAP2, RD1.INF on every level, start south of the up stair (0000:2978). ⚠⚠ RANDOM1.MIF: the game opens the LOOSE file first (0000:6B26) and the GLOBAL.BSA copy is another revision (25 of 32 levels differ; it reproduces 8 of the 112 named dungeons); BMT reads loose, else GLOBAL.BSA, and records which. Quest chest 0x8000 | ITEM[7] (⛔ not ITEM[13]): a generator option, off. The monster spawner (1194:86F2) is not synthesized.
#   ⚑ Arena BUILDING NAMES + the IMPERIAL PALACE GATE READ from ACD.EXE (2026-10-12, investigator + verifier, verifier binding; docs/formats/arena-building-names-20261012.md): NAMECHNK.DAT (loose, 58 lists) through 1194:080B (race = the province byte, 8 Imperial; race 1 one word, race 2 "sen", races 8-16 lists 47-49); store templates expand %ef (seed (row << 16) | col, first word), %n (seed (col << 16) | row: the two seeds are SWAPPED) and %ct (lower case, as stored); wilderness taverns (r % 23, r % 23, inland) and temples (r % 3, r % 5) are named by the door's chunk cell, seed (gy << 16) | gx, never by the city. The Imperial City's palace doors (60,127)/(61,127) are a gate to IMPPAL.MIF at main-quest stage 8 only (0000:4192); ⛔ never key Imperial behavior on the location id byte (0, as North Point's). ⚠ v1.04's record builder has no id 0x02/0xE0 temple override (`ArenaGenerationBuild.ForcesFirstTemples`). Not modeled: the Riverbridge 59-byte %nt test, %en's stale coordinates.
#   ⚑ Arena WILDERNESS WINDOWS (2026-10-12, `ArenaWildernessWindowPlanner`): each city's wilderness entry lists, after window (31, 31) (the city's quarters only, no named door), the windows holding its 2 nearest taverns, 2 nearest temples and 4 nearest dungeon doors, window = (cx - (lx < 32), cy - (ly < 32)) of the pick, one entry per window, labeled since `e38c1988c` with its city and window ("Thorkan Park wilderness (31, 29)") and holding in its detail every name it shows, then the dungeon doors (Explore > Maps' catalog search reads details; the foundation: "Arena IDs/census/export are unchanged and full names remain in searchable details"; built and tested by the foundation alone); key arena/city/p:l/wilderness/x,y, generated only when opened. Retail 1,886 windows (5..8 per city, none on an edge) and 1,059 dungeon entries. ⚠ A Shared map marker cannot open a document: a window's dungeon door names its dungeon, listed as a sibling entry. ⚠ Corners run -1..63 over the game's unbounded y * 64 + x: an edge window wraps to the neighboring row; one reading outside the grid is listed with no view.

#   Explore > Maps' Arena 2D map paints the textured TOP VIEW of the scene document (A3, `574d24793`, 2026-10-19), the
#   picture the CLI writes (A1 below), as a lazily streamed tile layer (`arena.top`): ArenaWorldSource.LoadMapAsync reads
#   NO model and builds no raster, it attaches a TopDownTileSource over the level's ladder; Shared's map streamer (S0b)
#   requests tiles only while the 2D view shows the map, the first tile builds the level's surface sets once from the
#   cached Preview model (one model and the last two surface sets retained by document id) and each tile renders
#   TopDownRasterizer into a RegionalMapRasterTileSource; a 3D-first open (Open in Map Viewer) builds nothing. Measured in
#   cycle 21 (the two explicit five-entry benchmarks, install directory and CD image, bench-citydata): gate G2's added
#   3D-first time -4 to +25 ms against 150, gate G1's added 2D time 89 to 453 ms against 1,000, every memory bound met.
#   ⛔ Gone with A3: the 2026-10-09 texture-average rasters (`ArenaMapTextureColors`, the mean opaque texel color of the
#   voxel's texture) and A2's placed whole-level raster (HELD 2026-10-15 at +363 / +199 / +168 ms 3D-first); the 10-15
#   lazy A2 variant is superseded in whole (TestOutput/textured-maps-a2-lazy-r2-20261019/FACTS.md). Thin walls and wall
#   outlines are vector shapes (S0c).
#   ⚑ Above it, a hidden "Automap (game colors)" layer (`arena.automap`, no exclusive group; `3ad7b93d`;
#   docs/formats/arena-daggerfall-automap-colors-20261014.md) draws ACD.EXE's own automap: readers 0000:303C
#   (interiors, cities) and 0000:3161 (wilderness, no fog) over MAP1, FLOR and the .INF's 1-based ids (slot + 1;
#   wall id map1 & 0x3F: LEVELDOWN 0x97, LEVELUP 0x95, MENU 0x4A, else gray), through AUTOMAP.IMG's own palette
#   (never PAL.COL), every cell seen at full intensity (0x15), empty cells transparent; `classic map export --colors
#   automap` writes it at the game's 3 px a voxel. ArenaLevelMarkers matches walls by the same ids (18 more
#   BLANK.MIF menu walls than the old high-byte rule).
#   CLI (A1, `d211e1f7`): `classic map export` paints the TOP VIEW of the scene document the
#   3D view draws (Core/Rendering/TopDown: the up-facing front of every surface, highest wins, MAP1/MAP2 tops over FLOR
#   on a tie), <stem>[_Lnn]_top.png at any --scale (a power of two from 1 to 128 px a voxel; automatic: up to 64 within
#   4,096 px). Floors (col, row) = (py, 63 - px) and caps (63 - py, 63 - px); 64 px a voxel is texel-exact for every
#   voxel texture, the world-mapped water/lava (one texel a native unit) only at 128, and below it the report says how
#   many texels a pixel averages; dry pits PAL.COL 0x70; passages under non-fog interior walls shown; doors, see-through
#   walls, edges and diagonals stroked unless --thin-walls off; --colors diagnostic or no install = the old hue planes.
#   Bucket-B pins (`00732d61`): every ladder level's SHA-256 against V1, a Python reference written from the RE docs
#   and the formats alone.

#   ⚑ The Arena v1.07 CD IMAGE is the install too (`809dfbc1`, 2026-10-15): a classic data root may be one file read
#   as the directory it holds (Core/Vfs/ImageDataRoot: root entries = loose files, the root GLOBAL.BSA read out whole
#   and parsed in memory, ArenaBsaParser.TryParse). ArenaLevelLibrary and ClassicModelCompanions follow it, so
#   records, catalog, maps, scenes and models from the .chd equal the unpacked build's (ArenaDiscInstallRetailTests).
#   ⚠ Only the ROOT GLOBAL.BSA: DEMOS\DELTAV\GLOBAL.BSA on the CD is the Delta-V demo's, another Arena-format
#   archive. ⚠ The CD ships CITYDATA.65 and no CITYDATA.00, so neither the image nor its tree generates cities,
#   wilderness or random dungeons (its catalog's 890 entries are the MIF files with their levels and the 70 RMDs).
#   ⚠ An image data root that holds an XnGine BSA at a companion archive location (BSI.BSA, 3D.BSA, 3D.BS6,
#   ARCH3D.BSA, BLOCKS.BSA) or a root GLOBAL.BSA above 64 MiB is REFUSED by ClassicModelCompanions
#   (NotSupportedException), never left silently empty.

#   The Steam install FOLDER (the one that holds ARENA beside DOSBox) opens as Arena since `326aa978e`
#   (2026-11-13; Read: ExploreSourcePlanner.Create, the planner Explore shares with `assets list`, the dialogue
#   audio commands and others). Before it that folder planned as a plain folder with no game and no analysis
#   (Read: the same member at `326aa978e^`): the owner's "Arena 2D-only and missing generated towns/overworld"
#   (Inferred: that route; the integrator's 02:31 entry: "Owner confirms Arena was opened from the game install
#   folder"). Order: a FILE never reaches the new branch (FileTypeDetector reads a J2ME JAR as an install in one
#   file, and a classic file it places in a detected install opens that install); a folder that IS a classic root
#   opens as that game, even one that holds another ARENA folder; plugins (.esm/.esp/.esl) at the folder, else in
#   its Data folder, win (several still wait for a choice in Load Order); only then the IMMEDIATE child named ARENA
#   (any case, HostPath.ResolveDirectory) whose markers GLOBAL.BSA + TEMPLATE.DAT detect Arena
#   (ClassicGameLocator.DetectFromDirectory). The selected folder stays the reload identity; assets and analysis
#   read the ARENA child. ⚠ No deeper search (other\ARENA is not found), and a missing marker leaves a plain
#   folder again. Since `7da61ac2a` (2026-11-13) `stats`, `list`, `show` and `render classic-world` take the same
#   folder too (Read): the first three through CliHelpers.ResolveAnalysisInput, which keeps a file or an exact
#   classic root as given, plans only an existing folder FileTypeDetector.Detect rejects with
#   ExploreSourcePlanner.Create and lets only its ClassicGameData result (the ARENA child) replace the reader input;
#   `render classic-world` through ClassicWorldNativeCaptureSelection.DetectInstall, which takes the install at or
#   above the folder first, then the planner's root only when ClassicGameLocator.DetectFromDirectory names Arena
#   (--profile still opens the path as given). Before, `stats` took the exact root and reported the outer folder as
#   "File not found", and `render classic-world` walked UP from its path, so both needed the ARENA folder itself.
#   The planner's boundaries hold: an exact install wins (in `render classic-world` also an install above the
#   folder), a folder with plugins at it or in its Data folder (one or several) is refused, and an incomplete,
#   other-named or deeper ARENA stays an error (CliHelpersAnalysisInputTests, 18 cases;
#   ClassicWorldNativeCaptureCommandTests, 12 new). ⚠ The heading names the selected folder (CliHelpers.InputLabel,
#   its last path component): on the Steam install the outer folder's `stats`, `list` and `show` output differs from
#   ARENA's only in that first line, and `render classic-world --list` is byte-identical (Measured by the integrator,
#   docs/complexity/arena-cli-root-parity-review-20261113.json: eight runs, exit 0, empty stderr; 1,186 records, one
#   START, 5,603 catalog entries, every one with 3D). ⚠ A folder nothing detects is still "File not found: <path>"
#   in `stats`, `list` and `show` (Cli_Common_FileNotFound), though it exists. Earlier integrator results
#   (docs/complexity/viewer-ui-water-terrain-digest-callable-cost-20261113.json): `assets list` on the Steam
#   folder exit 0 and `render classic-world --list` on its ARENA folder 5,603 entries, exit 0, "Catalog
#   capability listing, not rendering or GUI presentation acceptance" (the integrator's 03:03 entry: "including
#   generated cities/wilderness; GUI2D/3D presentation is still open"); "Main-GUI Arena catalog and 3D selection
#   acceptance" remains open, and the record's still-open GUI check of the outer install "does not establish
#   generated-world fidelity".
```
