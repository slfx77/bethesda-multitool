# Daggerfall compiled quests (.QBN), read from FALL.EXE (2026-10-13)

Status: **read, measured, independently verified; reader landed.** An investigator read the quest loader, the section
initializer, the dispatchers and the text scanner from FALL.EXE 1.07 and checked them against the 1.0 CD build; an
independent verifier rebuilt the loader and the parsers on its own and confirmed the decode with 14 corrections. Where the
two differ, the verifier's binding brief (its section 8) and corrections (its section 7) are what this document and the
reader follow. Nothing in that reading was emulated; section 4a (2026-10-14) was, through the real tick dispatcher of
both builds.

Receipts:

- Investigator: `TestOutput/daggerfall-qbn-re-20261013/REPORT.md` (scripts, disassembly dumps, `out/opcode_table.tsv`,
  `out/qbn_dumps/` for all 232 Steam files; inputs in `receipts/inputs.sha256`).
- Verifier: `TestOutput/daggerfall-qbn-re-verify-20261013/REPORT.md` (own loader `vle.py`, own parsers `myqbn.py`,
  `myqrc.py`, `mymaps.py`; outputs `v01`..`v44`, pins in `out/v41_pins.txt`).
- Reader package: `TestOutput/daggerfall-qbn-reader-20261013/` (a standard-library mirror of the C# reader,
  `receipts/scripts/mirror.py`, and its census over both corpora, `receipts/mirror_census.txt`).
- Opcodes 60, 63 and 84 (2026-10-14): investigator `TestOutput/qbn-60-63-re-20261014/` and verifier
  `TestOutput/qbn-60-63-re-20261014-verify/` (scripts only: both reports were lost in the 2026-10-15 TestOutput wipe
  and are restored in `TestOutput/daggerfall-quest-q1q2-20261015/receipts/`, the verifier's binding: confirmed with
  corrections). Names package: `TestOutput/daggerfall-quest-q1q2-20261015/` (`b3936f3f`).

Inputs: FALL.EXE 1.07 `0c89487d...1bea`, 1.0 `ee37d9e5...2b53`; Steam COUNT.DAT `b2f76fb9...32a6`, CD COUNT.DAT
`7c082493...b52d`. Addresses are 1.07 unless marked 1.0.

## 1. Container

The loader (`sub_4BDB7`) copies the whole file into a quest object and uses it in place; `sub_332F7` initializes the
sections. Record sizes come from the word table `sub_4BA70` writes (1.0 `sub_4A580`, identical): **19, 94, 34, 20, 24, 16,
33, 14, 87, 8** for sections 0..9.

Header (60 bytes):

| Offset | Field |
|---|---|
| 0x00 u16 | quest id (runtime; 0 in the file) |
| 0x02 i16 | questor faction (runtime; set when the name's sixth letter is 'Y') |
| 0x04 u16 | runtime word (written by the unused ops 66 and 67) |
| 0x06..0x0D | the quest's 8-character name (runtime strncpy) |
| 0x0E | unused |
| 0x0F u8 | 1 exactly when a symbol table is present (232/232); runtime bit 1 = reward given |
| 0x10 + 2s | i16 record count of section s |
| 0x24 + 2s | i16 file offset of section s (read with movsx) |
| 0x38 u32 | symbol table offset, 0 = none |

Bytes 0..14 are zero in every retail file. The board's old "16 zero bytes in 225 files" is the 225 files without a symbol
table; the u16 at 36 is the item section's offset, always 60.

**Tiling (the parse's only refusals):** sort the non-empty sections by offset; they must tile exactly from byte 60 to the
symbol table (or to EOF without one). The symbol table is 27-byte entries ending with a FULL 27-byte record whose first byte
is 0, and that terminator ends the file. An empty section may carry any offset. A negative count, a gap, an overlap, a
truncation or trailing bytes refuse the file. Holds on 232/232 Steam and 231/231 CD files; one size off by one keeps only
the files where that section is empty, two sizes swapped keep at most 21, the counts read two bytes off keep none.

**Writer order (a diagnostic, never a refusal):** item, place, NPC, sections 1 and 5 (empty, at the start of the next
written section), clock, state, foe, action, then the symbol table; section 2's offset is 0. 232/232 and 231/231. The order
of 1 against 5 cannot be told apart.

| s | Section | Size | Notes |
|---|---|---|---|
| 0 | item | 19 | |
| 1, 2, 5 | unused | 94, 34, 16 | empty in every file; no 1.07 code reads them (the sizes rest on the exe table alone) |
| 3 | NPC | 20 | |
| 4 | place | 24 | |
| 6 | clock | 33 | |
| 7 | foe | 14 | |
| 8 | action | 87 | |
| 9 | state | 8 | |

Every named record (items, NPCs, places, clocks, foes, states) leads with its own index: 4,521/4,521.

## 2. Records

"Runtime" fields hold zero or residue in the file and are exposed raw.

- **Item (19):** +2 flags (bit 1 gold; bit 0 undecoded, on 24 records; 0x80 runtime, cleared by qkey); +3 and +5 i16:
  gold high (+3) and low (+5) bounds, both -1 = level-based gold (112), else template group (+3, -1 random) and subgroup
  (+5, -1 random); a letter is group 9 subgroup 5 (127), its text +0x11; +7 hash; +0xB runtime object; +0xF and +0x11
  message ids, **0 = none**.
- **NPC (20):** +2 u16 flags: low byte scope, **0 local, 0xFF random, any other value remote** (retail: 1, and one 0x8C in
  C0B10Y07); 0x200 female, 0x400 male, **0x200 tested first** (both set on 17 NPCs); 0x100 a mode bit; the high nibble of
  byte 3 is cleared at load (daggerfall-unity's "face"; at run time 0x2000 = op 82 mute, 0x4000 = op 81, 0x8000 = hidden from
  dialog). +4 i16 kind: >= 0 people group (21 = the questor), -1 FACTION.TXT faction at +6 (94/94), -2 faction type, -8
  FACTION.TXT individual (52/52), -3..-7 as section 5a. +8 hash, +0xC runtime, +0x10 and +0x12 message ids (0 = none).
- **Place (24):** +2 = 0 in the file (0x40, 0x80 runtime); +3 scope 0 permanent, 1 local, 2 remote (rewritten at load);
  permanent: +4 MAPS.BSA location id (an exterior's header id at +33, or a dungeon's, which is its exterior's + 1), +6 sub id
  (1, 2 or 0xFA01..0xFA0C on exterior and dungeon places alike); otherwise +4 = 0 building / 1 dungeon, +6 type (-1
  random), +8 filter (-1 any, 0 flag 0x4000, 1 flag 0x1000); +0xA two residue bytes; +0xC hash; +0x10 runtime; +0x14 and
  +0x16 message ids.
- **Clock (33):** +2 u16 flags, +4 kind, +5 and +9 i32 minutes, +0xD and +0x11 runtime start and duration, +0x15 and +0x19
  i32 endpoint indices A and B, +0x1D hash. Kinds: 0 random(+5, +9), 1 fixed +5, 2 and 4 travel to A, 3 A to B, 5 to A then
  A to B; travel is x1.5 plus 10,080 minutes per listed endpoint type; 0x10 doubles. Kinds 2..5 use A, 3 and 5 also B;
  0x100 / 0x200 make A / B an NPC instead of a place; kinds 0 and 1 zero A and B at load. Expiry: 0x1 or 0x2 set 0x80, else
  0x4 toggles it, 0x8 re-arms (else 0x40 is cleared), and the first state with the clock's hash gets 0x80. 0x40, 0x80, 0x400
  are runtime. 365/368 clocks link to a state (no state: S0000003, S0000007, S0000999).
- **Foe (14):** +3 monster id (0x80 and up a class, id & 0x7F; below 0x2B a creature), +4 group size, +5 runtime kill
  counter, +6 hash, +0xA runtime.
- **State (8):** +2 global flag, +3 local value (0 in the file) or global variable index (all below 64), +4 hash. Hash 0x7E
  ("~") repeats among global states in 8 files, 0xF5 in Q0C10Y00; clock expiry takes the first.
- **Action (87):** +0 i16 opcode, +2 flags (0 in the file; runtime done bit), +4 i16 the file's operand count, +6 five
  15-byte operand slots, +0x51 i16 message (-1 none; bit 15 = an engine TEXT.RSC id in the low 15 bits, unused in retail;
  else a QRC id), +0x53 runtime timestamp.
- **Symbol (27):** 20-byte NUL-terminated name (residue after the NUL), +0x14 section, +0x15 i16 index, +0x17 runtime
  pointer. 142 entries in 7 files, all naming their record.

## 3. Operands and COUNT.DAT

Operand slot (15): +0 flags (bit 0 negates; only on state references, 298 retail), +1 u32 packed reference
`(section << 8) | (index & 0xFF)` or 0x12345678, +5 i16 section word, +7 i32 index or value, +0xB runtime pointer.

The loader resolves in this order: the immediate marker first; then -1 (absent: a true condition, a no-op setter) or -2
(absent list entry, always section 9) in the i32 at +7; else section = packed `sar` 8 and index = packed & 0xFF. It never
reads +5 and never range-checks. Op 9 alone reads its spawn chance from slot 3's +5 word (0x2961A); op 87 reads it from
the i32 at +0x3A (slot 3's +7), and so does op 84, which plays only when rand(1, 100) is at most that value (0x2B126,
1.0 0x2AB21). Retail op 9 immediates hold the same value in both words (207/207); op 87's +5 is 0; op 84's one retail
action, S0000977 #7, stores 25 at +7 and 0 at +5, the value daggerfall-unity prints ("play sound vengence 5 0").

**The loader overwrites +4 with `COUNT.DAT[opcode] - '0'`** (0x3359B..0x335B0; `count.dat` is read at 0x4EFC6), so the
effective operand count is COUNT.DAT's. Eight op-7 records store 2 where COUNT.DAT says 5 (80C00Y00#19, A0C00Y06#16,
A0C01Y06#23, B0C00Y13#17, C0B3XY09#7, C0B3XY09#22, O0B00Y00#12, O0B10Y00#12); their slots 2..4 are residue copied from the
previous record, and the op-7 handler (loop bound 5) clears what they resolve to: A0C00Y06#16 slot 2 is state 4 (hash
0x1B7D3); C0B3XY09#7 slot 4 is packed 0 (item 0) with +7 = 0x04000000. The dispatcher has 88 entries in 1.07 and 87 in
1.0; the Steam COUNT.DAT holds 89 digits (op 87 = '5', op 88 = '0') and the CD's 88 (op 87 = '0').

Steam operand census over the COUNT.DAT counts: 10,644 consistent references, 2,055 immediates, 2,415 absent, 1,392 absent
list entries, 1 reference whose stored words disagree (C0B3XY09#7 slot 4). CD: 10,830 / 2,080 / 2,473 / 1,425 / 1.

## 4. Opcodes

1.07 dispatch: tick dispatcher `sub_29958`, jump table 0x299B4 (88 entries); event walker `sub_2B26B` for ops 1, 2, 3, 5,
21, 28, 71, 73, 78 (`sub_2C406` also 78; `sub_317AE` walks op 76); no handler in either for 14, 15, 18, 32, 40, 41. 69 of
the 88 opcodes occur in Steam retail over 5,655 actions (busiest: 6 end quest 492, 52 when and 491, 51 say 449, 12 start
timer 353, 23 log step 321). Names are from daggerfall-unity's decompiled scripts of these exact files (MIT, a naming
oracle only) and the handler reads:

| op | name | op | name | op | name | op | name |
|---|---|---|---|---|---|---|---|
| 0 | place item at | 22 | place foe at | 44 | destroy npc | 65 | legal repute |
| 1 | toting item and npc clicked | 23 | log step | 46 | hide npc | 68 | restrain foe |
| 2 | killed foe | 24 | remove log step | 48 | restore npc | 69 | cast spell on foe |
| 3 | clicked item | 26 | get item | 49 | cure disease | 70 | have item set |
| 4 | give pc | 27 | reveal place in province | 50 | play video | 71 | clicked npc with gold otherwise do |
| 5 | dropped item at | 28 | clicked npc | 51 | say | 72 | make pc ill with |
| 6 | end quest | 29 | prompt | 52 | when and | 73 | cast spell do |
| 7 | clear | 30 | place npc at | 53 | when or | 76 | give pc notify |
| 8 | start quest | 31 | daily from to | 54 | make item permanent | 77 | level completed |
| 9 | create foe every | 34 | pick one of | 55 | add npc face | 78 | when individual available |
| 10 | add dialog | 35 | start task | 56 | drop npc face | 79 | when repute with individual at least |
| 11 | dialog link | 36 | take item from pc | 57 | item used do | 81 | create npc at |
| 12 | start timer | 37 | repute with npc exceeds do | 58 | cure vampirism | 82 | mute npc |
| 13 | stop timer | 38 | rumor mill | 59 | cure lycanthropy | 83 | transfer pc inside |
| 19 | reveal place | 39 | give item to foe | 61 | change repute with | 84 | play sound every |
| 21 | injured foe | 43 | pc at place set | 64 | drop foe face | 85 / 86 | add / drop npc as questor |
| | | | | | | 87 | send foe every (1.07 only) |

Named since 2026-10-14 (both builds' handlers read by an investigator and an independent verifier, confirmed with
corrections; names landed in `b3936f3f`): **60 play sound** (BMT's name: no source names it, and daggerfall-unity
prints `_0x3c_`; its handler, 0x2A976, 1.0 0x2A3ED, makes op 84's play call without op 84's gates and without a done
check) and **63 add foe face** (op 55's add-face worker given a foe, 0x2AAA9, 1.0 0x2A520; daggerfall-unity's "add
foe _x_ face"). Section 4a has both.

Unnamed (shown as `op<N>`): 14, 15, 16, 17, 18, 20, 25, 32, 33, 40, 41, 42, 45, 47, 62, 66, 67, 74, 75, 80. Of these,
17 occurs in retail in both builds (A0C10Y05#4, B0C00Y13#1) and 42 twice on the CD only (N0B21Y14#44, R0C11Y27#61).

Cross-build: the 1.0 op-7 handler and condition evaluator lack 1.07's null checks; op 65's +/-100 clamp is 1.07-only;
op 6's -2 reputation applies only when no reward was given; 1.07 refuses N0C00Y01.QBN by name at load. Op 87 replaced op 9
in S0000009/10/12 and also appears in K0C30Y03 and S0000021 (6 actions in 5 files).

## 4a. Quest sounds and HUD faces

Read from both builds' handlers and independently verified on 2026-10-14 (the verifier's report, restored in
`TestOutput/daggerfall-quest-q1q2-20261015/receipts/qbn-60-63-re-20261014-verify.REPORT.md`); [EMULATED] means the
shipped bytes run through the real tick dispatcher in both builds.

- **Sounds.** Ops 60 and 84 call the play routine `sub_69938` with slot 1's +7 (action +0x1C), the 'Move' object
  [0x195AA4] as the source (the player, inferred) and priority 110. The id is looked up in DAGGER.SND BY ID: `bsa_find`
  returns the first directory entry carrying it (0x13087..0x1308F), so retail id 220, stored at entries 300 and 376,
  plays entry 300. A missing id prints "Code: %d not found in %s" and exits with code 10 when sound is present, so in
  play it is fatal. Three channels: a new sound takes a free or finished one, else stops the first of LOWER priority,
  else is dropped.
- **Op 60** has no done check: it plays again on every quest tick (at least once per frame) while its owner is set
  [EMULATED]. Retail's one op 60, B0B71Y03 #61 (sound 19), ends its quest in the same pass, so it plays once
  [EMULATED on the real records #60..#63].
- **Op 84** plays when the minute clock [0x195BF4] (SAVEVARS +0x3C9) differs from the action's +0x53 timestamp, the
  clock modulo slot 2 is 0 and rand(1, 100) is at most slot 3's +7; it then stores the timestamp [EMULATED]. Retail's
  one op 84, S0000977 #7: sound 386 every 5 minutes, 25%.
- **Faces.** The HUD face table at 0x195A14 (SAVEVARS +0x7D) is 10 entries of 10 bytes (a code byte: bit 7 female, bit 6
  race byte 1, bit 4 KIDS, low nibble the image; the quest id's low byte; a u32 key; a u32 runtime image pointer), ONE
  table shared by every running quest and by op 55: an add made while all 10 are live is dropped. The drawer shows each
  live entry at x = 8 + 32k, y = 36.
- **Keys.** Op 55 keys an NPC's face by the object's u32 RecordId (+0x1F); op 63 keys a foe's by its u16 quest-foe
  serial (+0x1D; the counter starts at 60,000, SAVEVARS +0x39F). Ops 56 and 64 drop by the RecordId, so op 64 NEVER
  removes a face op 63 added; the face goes when its quest unloads (op 6) and, in 1.07 only, when a load finds its quest
  gone [READ, EMULATED; in the user's saves 0 of 2 quest foes carry equal keys]. Retail never shows it: every end of
  K0C00Y09 unloads the quest, which clears the face.
- **Images.** FACE00I0, FACE01I0, FACE10I0 and FACE11I0 (set 2f + r: f the sex, r the race byte), a random image 0 to
  9; KIDS00I0 record f + 2r for a non-Monster of faction 514 (op 55). The race byte comes from a 62-entry table (1.07
  0x1841E3) indexed by the CURRENT region: 1 for 27 regions (the three named Hammerfell and Sentinel among them), 0
  for 35 (the three named High Rock, Daggerfall, Wayrest and Orsinium Area among them). Op 63's sex is the Monster
  data +0x40 bit 0, which nothing traced writes for quest class foes (section 7).

## 5. Names, text and pairing

The symbol hash is `h = (h << 1) + byte`, 32-bit, to the NUL (`sub_998C8`); "ab" = 292, "zap" = 0x31A. It sits at item +7,
NPC +8, place +0xC, clock +0x1D, foe +6, state +4. The symbol lookup (qkey, `sub_2CE9E`) searches items, places, NPCs,
foes, clocks in that order and takes the first match; states are read only by clock expiry.

QRC macros (`sub_4633F`, parse.c): '_' or '=' opens; extra '_' add 0x10 to the mode, extra '=' add 1; the name runs to
'_' or '`'; a '`' takes a second name. Forms in Steam text (every table entry read to its 0xFE): `_x_` 3,533, `___x_`
962, `=x_` 899, `__x_` 602, `==x_` 116, `____x_` 7; no backtick. The same loop sends '%' to a text-code branch (0x4651E)
that BMT does not emulate.

The game pairs a QBN with the QRC of its OWN name ("%s.qrc", 0x3E737..0x3E770). Five QBNs have none (80C00Y00, A0C00Y04,
N0C00Y01, P0B1XL08, R0C40Y23). P0B10L08.QRC is very likely P0B1XL08's text (33/33 of its macros name P0B1XL08 records,
against at most 20/33 elsewhere), but the game never attaches it. Under the game's pairing, 1,404/1,404 message references
resolve (CD 1,443/1,443) and 6,118 of 6,119 macros (CD 6,211 of 6,213): the one Steam miss is a literal `_ _` in A0C00Y06
message 1011 (the name is a single space); the CD adds 50C00Y00 message 1015's `_2ndparton_`, whose hash names only a
state, which qkey never searches. (The verifier's 6,112/6,113 reads each id once and to the next table offset; the
investigator's 6,146/6,147 attached P0B10L08.)

Other id spaces: permanent places resolve against MAPS.BSA (Steam 11 exterior + 19 dungeon of 30; CD 11 + 18 of 29);
NPC factions and individuals against FACTION.TXT (Steam 94/94 and 52/52; CD 96/96 and 49/49); foes are creatures 0..40 and
classes 128..145.

## 5a. Value names (read 2026-12-01)

Read from FALL.EXE 1.07 alone and checked by an independent second read (package DF-QUEST-VALUES, `read/READ.md` and
`verify/VERIFY.md`; nothing refuted, the corrections below folded in). Addresses are 1.07 link-time VAs. The tables are
restated in `DaggerfallQuestValueTables`; the 1.0 CD and the 1996-10-21 demo hold identical creature, class, template
and group tables (1.0 at 0x172FBA, 0x16CBCE, 0x16D0FE, 0x175E60), and the 1.0 CD's FALL.EXE also holds the talk
building types and the knightly-order ids (found by content; not compared in the demo). Only the 1.0 tables and its qkey
reads were compared, not its code: BMT names the 1.0 CD's values by 1.07's rules (98 and 99, 0x93, the group 7, 11 and
13 forcing), which no retail 1.0 value is known to contradict.

- **Foe +3, monster id.** `sub_3323C` passes it to `sub_78566`: 98 and 99 become 0; from 0x80 a class, index
  `id & 0x7F`, stats from `CLASS%02d.CFG`; below, `ENEMY%03d.CFG` from MONSTER.BSA. The CFG branch tests the class's
  sprite set (0x1878FC, 43..59 for the 19 classes), not the id, with the same outcome for every real class. Id 147
  (0x93) is zeroed and loads ENEMY000.CFG (the Rat's stats); its name entry is a null pointer. qkey prints
  `[0x17CAFA + 4*id]` from 0x80 (0x2D4FB; 18 classes, "Custom" for 146, null for 147) and the creature table 0x1830E6
  below (0x2D517; 43 creatures; past 42 the pointer array runs on into ingredient names, "Nux Vomica" first). The game
  prints the exe's spellings ("Sorceror", "Sabretooth tiger", "Earth Atronach"), never the CFG names. `=foe_` (mode 1)
  prints a generated name instead (`sub_8B43B`, not read). Steam: 393 foes in 54 values, all named (creatures 207 in 36,
  classes 186 in 18); 1.0 CD 397, 1997 CD 438, demo 56, all named; no retail foe stores 98, 99, 146, 147 or 43..127.
- **Item +3 group, +5 subgroup** (not gold). `sub_32EC8`: a group below 0 is drawn by `rand() % 28` until the group has
  a list (25 groups: 0..27 but 4, 5, 11); a subgroup below 0 goes to `sub_5E450` (not read); otherwise `sub_5E540`:
  group 4 takes the subgroup-th MAGIC.DEF record whose +0x20 is 0 (`sub_60430`), group 5 the subgroup-th whose +0x20 is
  not 0 (`sub_6077F`), group 11 template 0x11F "Map", else the group's list (0x185F88, u16 lists ended by 0xFFFF) into
  `sub_5DE74`, which forces group 13 to 0x11C "Painting" and group 7 to 0x115 "Book" and copies the template's 32-byte
  name (288 records of 0x30 at 0x17D22A). It also rewrites the stored subgroup of groups 9 (0, 1, 4 to 2) and 10 (11 to
  10), and groups 6 and 12 swap the stored group by the player's sex, all after the template is chosen: no name changes.
  MAGIC.DEF: u32 count, 62-byte records (retail 59: 36 for group 4, 23 artifacts). qkey prints the amount for group 28
  subgroup 0 (gold), a book's title for group 7, else the item's name through '%it' (0x4847E; an enchanted item through
  `sub_4A56A`, not read, so what an artifact or a group 4 item prints is medium confidence). Steam 481 items in 99
  values: 202 fixed templates (127 letters, 10 books), 26 artifacts, 28 group 4 (all random), 87 random, 138 gold, none
  unexplained (one group 13 subgroup 3, past its one-entry list, is a Painting).
- **NPC kind 0..20, people group.** `sub_339B2` (and `sub_337AD` for a local or remote building place's +6) accepts a
  candidate whose MAPS.BSA building type (+0x18 of the 26-byte building record) equals the kind, except that 17..20
  accept each other; kind -6 accepts any type below 17. Kind 11 accepts every guild hall (the early faction 40 test at
  0x33A54 changes nothing). The game never prints a people group; its talk menu names types 0, 2, 3, 5, 6, 8..15 (13
  bytes at 0x179D0C, names at 0x179D19: Alchemists .. Taverns); 16 (no talk name) holds the rulers' factions in
  MAPS.BSA, 17..20 (no talk name) mostly no faction (18 also the Thieves Guild and the Dark Brotherhood): palaces and
  homes, an inference (medium confidence) that BMT's text marks as inferred. Steam 67 records in 11 values + 172
  questors; building places 101.
- **NPC kind -2, faction type.** `sub_1961A` picks a random faction whose record byte +0 (FACTION.TXT `type:`) is the
  value; 10 picks one of ten knightly orders at 0x17A270 (368, 408..411, 413..417, each FACTION.TXT type 2). FALL.EXE
  names no type; FACTION.TXT's header comment does (`; facDAEDRA 0` .. `; facPEOPLE 15`, alike in the four retail
  copies; the 1.0 file differs elsewhere). Steam 53 records in 6 values (0, 6, 7, 8, 9, 10).
- **NPC kinds -7, -5, -4, -3.** The value is another NPC of the program (`sub_30A23`); the NPC waits a pass while that
  one has no object. -5 takes its faction; -4 and -3 one of its faction's three `enemy:` / `ally:` factions at random,
  or 510 (The Merchants) when it lists none, and become kind -5 when its faction has no record (0x321E0, 0x32257); -4
  with the value 10000 a faction whose record's reputation (+0x1D, FACTION.TXT's `rep:`) is below 0, else kind -6; -7
  the opposite sex (the male flag 0x400 when the other's flat is female, FLATS.CFG's byte 6 bit 0, else the female flag
  0x200), then kind -6. Steam: -7 11, -6 8, -5 9, -4 8 (one 10000), -3 39.

BMT (DF-QUEST-VALUE-NAMES): `DaggerfallQuestReferenceIndex` names each of these values; `DaggerfallQbnNames` takes a
foe's creature or class name and an item's template name as the record's display name (`F0="Daedroth"`, `I2="Ruby"`),
but not a letter's, a book's, a random pick's or an enchanted item's: an artifact or a group 4 item prints through
`sub_4A56A`, not read, so its value is named as the MAGIC.DEF record it selects and its record keeps its `I#` label.
People groups, faction types and kinds -7..-3 name the value only.

## 6. BMT reader

`Core/Formats/Daggerfall/`: `DaggerfallQbnFile` (Parse / TryParse; typed `Items`, `Npcs`, `Places`, `Clocks`, `Foes`,
`States`, `Actions`, `Symbols`, `SymbolTerminator`; `RecordBytes` for any section; `FindByHash` in qkey order and
`FindStatesByHash`, both returning every match; `MessageReferences`; `Diagnostics`), `DaggerfallQbnOpcodes` (the baked 1.07
and 1.0 tables, `FromCountDat`, `ForDataRoot`, names, dispatch), `DaggerfallQbnSymbolHash`, `DaggerfallQrcMacroScanner`,
`DaggerfallQuestPairing` (the probable-sibling note), `DaggerfallQbnDumpWriter` (the listing). `DaggerfallQuestFile` carries
the decoded `Program` beside the raw bytes, and DQST records carry its counts, opcode census, diagnostics and listing
(`show` prints it; `classic text <file>.QBN` prints the listing; `classic text -s quests` summarizes each program and,
since the owner's answer of 2026-11-23, lists under each quest's text what its program refers to, one line per value,
led by the record's display name).

Since `b3936f3f`: `DaggerfallQbnNames` holds the naming order the listing and the census share (symbol table, QRC
macro, game data, synthetic label; a permanent place and a kind -8 individual take their data name, shown after '='
in quotes, never after ':', and since the owner's answer of 2026-11-23 a kind -1 faction person takes its faction's
name the same way, the record being a person of the faction, not the faction); `DaggerfallQuestReferenceIndex`
(`ForDataRoot`, `Resolve`) names what a program points
at from the install's own files: permanent places from MAPS.BSA by the exterior's or the dungeon's own id (an id
two locations share is listed, never resolved), FACTION.TXT factions and individuals with every name an id declares,
DAGGER.SND sounds by id (the first entry wins), and the anim%04d.vid movies and s%07d.qbn quests against the data
root's files (the 1.0 CD keeps DAGGER.SND only inside PACKED.DAT, which is not read); `DaggerfallQuestReference`
carries each value's kind, status, provenance and targets by key; `DaggerfallQbnOpcodes.UnitOf` gives the slots whose
handlers fix a meaning their unit (op 60/84 slot 1 a sound id, op 84 slot 2 minutes, op 50 slot 1 a movie, op 8
slots 1 and 2 a quest range). DQST records gain `References`, and `classic text <file>.QBN` names from the files
beside it. Retail (`DaggerfallQuestReferenceRetailTests`): the Steam install names 10 of 10 op 50 movies and 30 of 30
op 8 quests (the 1.0 CD 9 and 30), and of its 2,478 quest states 76 take a symbol-table name, 185 a QRC macro and
2,217 a synthetic label (89%); Npc 98 (50 individuals and 48 faction people; the 1.0 CD 97, 48 and 49) and Place 29
records take a game-data name. Since DF-QUEST-VALUE-NAMES (section 5a) every foe value and every non-gold item value is
named too, with MAGIC.DEF read from the data root (and by the Assets quest preview, beside the quest), and Foe 313 and
Item 45 records take a game-data name (the 1.0 CD 317 and 53; `DaggerfallQuestValueNamesRetailTests` pins the value
census).

Diagnostics on retail (Steam and CD alike): 8 `OperandCountDiffers`, 1 `OperandIndexAliases` (the C0B3XY09#7 residue),
3 `ClockWithoutState`, 5 `TextMissing`, and `MacroUnresolved` 1 (Steam) / 2 (CD). Nothing else fires.

## 7. Open

- Names of opcodes 17 (in retail, both builds) and 25, 42, 45, 47, 62, 66, 67, 74, 75, 80.
- What writes the Monster data +0x40 sex bit op 63 reads for quest class foes (if nothing does, op 63's portraits
  always come from the male sets); the nested quest tick reachable from op 4's message routine, not traced to a
  condition.
- Value names still open (section 5a): what an enchanted item prints (`sub_4A56A`), which book a book item is
  (the BOK id choice in `sub_5DE74`), how a random subgroup is picked (`sub_5E450`), a dungeon place's type 0..15
  (`sub_87F76`), the `=foe_` and NPC generated names (`sub_8B43B`), a permanent place's sub id, spells, diseases.
- No consumer of op 38 (rumor mill) exists; op 78's event path sets slot 1, which retail fills with an immediate (looks
  like a defect; not emulated).
- Kinds below -8, building types above 20 (MAPS.BSA holds types 23 and 24; no quest names them), item flag bit 0,
  header +4 and +0xE, global variable names.
- The QRC scanner's '%' codes are not emulated, so macro counts assume no '%' code swallows a macro character.
