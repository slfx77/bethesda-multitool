# Battlespire GAME.EXE: the talk tables of TXT.BSA as the game reads them, read 2026-12-01

Two independent reads of GAME.EXE for the matrix cells battlespire/dialogue and battlespire/records (package
BS-TALK-READ: the read, and its verifier, which wrote its own loader, BSA and BS6 readers and talk model from scratch),
and a third, independent pointer-exact Python model of the same routines written by package BS-TALK-VIEW to pin its
tests (TestOutput/matrix-plan-20261116/BS-TALK-VIEW/measure). Where the verifier corrects the read, the correction is
folded in below and marked (VERIFY n). Sections 6.4 and 16 are new.

**Sources.**
- GAME.EXE of the Steam install, 1,228,254 bytes, sha256 `a07299044a65d3294450ada6312908c90d26a6b265d13806010dd16527e0ee3e`
  (the file `reference/battlespire.md` names). Addresses are its flat addresses.
- The 1997 CD's GAME.EXE is NOT the same file: 1,214,687 bytes, sha256
  `a0583984ee2470c3a98b0d79af0da6c4b5b631f25f6c33f92275aa44a6150841` (`Sample/Builds/... (1997-11-13, PC - Final)/batspire/
  GAME.EXE`). Its talk string block stands at file 0x103CE0 (VA 0xD62E0); of the talk strings it lacks only `jm1a21`,
  and its reply draw silences `jm1a11` alone (VERIFY 7: its built-in flag table at 0xF1374 holds the same 26 records,
  `InvVoidguide1` and `Pauldron` included; the read's "lacks three" came from a NUL-delimited search that fails on both
  files). Everything below is the Steam executable.
- TXT.BSA (Steam and CD byte-identical, sha256 `bd821d25f2c31356fe2e34d9f93f0f9c8d591a4bd331d94d80ba5bc5a854d2b6`),
  BS6.BSA (sha256 `cbc3d1513e536ab9b4235b84f12feff6a6e9ec6637805f1ccbcd79c9e6bd9d77`), the directories of FLC.BSA (Steam)
  and WAVES.BSA (CD, `batspire/WAVES.BSA`), read-only.
- **Method.** Own readers only: an LE loader, capstone listings with every relocated operand annotated, fixup
  cross-references, census scripts that emulate the code's own text rules over the retail tables (the read); the same,
  written again (the verifier); and a third model (BS-TALK-VIEW measure: talk.py, m1 to m9). Nothing was built, run or
  emulated beyond Python models of code read; no game file was copied out of the archives.
- `out/rNN` and `out/vNN` name the read's and the verifier's output files (TestOutput/matrix-plan-20261116/BS-TALK/read/
  out and verify/out); `m1` to `m9` BS-TALK-VIEW's measure scripts and their `.out.txt` files.
- **Labels:** [Read] code at the stated address; [Measured] counted over the retail files; [Inferred] reasoning beyond
  those; [Open] not settled.

## 0. The container

[Read] `MZ` stub, `e_lfanew` (0x3C) = 0xB680, an `LE` header there (DOS/4G). 220 pages of 4,096 bytes from file offset
0x50A00, page map sequential. Three objects:

| Object | Base | Virtual size | Pages | File offset | Use |
| --- | --- | --- | --- | --- | --- |
| 1 | 0x10000 | 0xAD900 | 1..174 | 0x50A00 | code (EIP 0x601B0) |
| 2 | 0xC0000 | 0x18D1 | 175..176 | 0xFEA00 | data |
| 3 | 0xD0000 | 0x72F990 | 177..220 | 0x100A00 | data, strings, BSS (ESP 0x72F990) |

32,001 fixup records: 31,999 32-bit offsets (source type 7) and 2 16-bit selectors; no self-relative fixups, so calls
are plain `E8 rel32` and data references are relocated `disp32`/`imm32`. A string's file offset converts as
VA = 0xD0000 + (file - 0x100A00) (out/r01).

## 1. Verdict

Talking is a two-file program per talker. A talker (a monster or a placed object) names a three-character **prefix**
("SK1"); the game opens `<prefix>*.TXT` in TXT.BSA and keeps two files: **the talkcheck file** (`XXnB`, or `XXnM` /
`XXnF` by the player's sex) that chooses where a conversation starts, and **the talk table** (`XXnT`) of Saycode rows
(an NPC line) and reply rows (a player line with up to three CHECKs, a GoTo, an action and a SET). The game reads both
as tab-separated text with **fixed column numbers**, finds rows by **case-insensitive prefix compare on column 1**, and
holds all state in **flags**: names hashed to 32 bits, each true or false, either local to one talker or global, reset
when a level is left. CHECKs are left-to-right `&flag` / `TRUE` operands joined by `and`, `or`, `not`; a reply's SET1
only ever sets one flag to true; actions are 24 verbs; GoTo is a Saycode, `END`, or a random "NN-NN: code" list.

## 2. The string block

[Read] Steam VA 0xD6A44..0xD6C3B (file 0x107444..), every string with its relocated references (out/r03):

| VA | String | Referenced at | Use |
| --- | --- | --- | --- |
| 0xD6A44..0xD6A71 | `SK VM DR SD SN GH WR MD FR FT MA CF SR DS ML DL` | pointer table 0xF1C86..0xF1CC2 | the 16 monster kinds' two-letter codes (section 3) |
| 0xD6A74 | `%2stalk00.flc` | 0x580C3 | first talk animation |
| 0xD6A82 | `covr00.bsi` | 0x58106 | talk screen picture |
| 0xD6A8D | `ZZ` | 0x581F3 | end-of-talk special case (section 12) |
| 0xD6A90 / 0xD6AA0 | `%2stalk%02d.flc` / `%2swait%02d.flc` | 0x58292 / 0x582E0 | animation step |
| 0xD6AB0 | `%s*.txt` | 0x585C5 | the table search |
| 0xD6AB8 | `talkcheck` | 0x58797, 0x587EC | talkcheck section |
| 0xD6AC2 | `talktable` | 0x58867 | talktable section |
| 0xD6ACC / 0xD6AD7 | `GotoRandom` / `random` | 0x588DB / 0x58902 | random start |
| 0xD6ADE / 0xD6AE2 / 0xD6AE5 / 0xD6AE9 | `and` / `or` / `not` / `true` | 0x58B47 0x58E9B 0x59C60 / 0x58B5D 0x58E7C / 0x58B75 0x58EBA / 0x58DAD 0x58DD5 | CHECK words, action chain |
| 0xD6AEE | `[[` | 0x592FB | narration lines |
| 0xD6AF1 / 0xD6AF8 | `jm1a11` / `jm1a21` | 0x5931A / 0x59332 | voice exceptions |
| 0xD6AFF | `Armor` | 0x59A8E | read by sub_59a7f (callers 0x4271C, 0x4AC6F; not talk) |
| 0xD6B05 | `end` | 0x59D3C | GoTo END |
| 0xD6B09..0xD6BFB | `SUMMON` `COMMAND` `COMMANDALL` `AND` `DROPREADYWEAPON` `PCATTACK` `MONSTERATTACK` ... `TELEPORT`, `chop2.smk` | 0x59DE8..0x5A3DA | action verbs (section 9) |
| 0xD6C04 / 0xD6C12 | `%2stalk0?.flc` / `%2swait0?.flc` | 0x5A700 / 0x5A746 | animation counts |
| 0xD6C20 / 0xD6C27 / 0xD6C30 | `PCMale` / `PCFemale` / `SkelServe` | 0x5AE4C.. | flags the game writes itself |

Confidence: High.

## 3. Who talks, and which file

### 3.1 The talker's prefix: sub_583e1

[Read] `sub_583e1(object, isType6)` returns a pointer to a NUL-terminated prefix, or 0:

1. The table at 0xFE684, `[0x16BEEC]` entries of 8 bytes (object id, 4 bytes of text): the entry whose id equals the
   object's `+0x1D` (0x583FB..0x58434). The BS6 loader fills it from every **STRU record of kind 0x6C** under an OBJD or
   a FLAD: it stores the object's id and reads the RAWD into the next 4 bytes (0x24A9F..0x24ADD).
   ```
   00024a9f: cmp dword ptr [ebp - 0x14], 0x6c
   00024ab4: mov dword ptr [edx + 0xfe684], eax      ; object +0x1D
   00024ad5: lea edx, [eax + 4]
   00024add: call 0x71248                            ; RAWD -> +4
   ```
2. Else, when the object is not type 6 and is type 0x12 (a monster), the **static table at 0xF1CC6**: 5 entries of
   5 bytes per level, row `[0xDA43A] - 1`, each a kind byte and a 4-byte prefix; the first entry whose byte equals the
   monster's kind `+0x28B` wins (0x58450..0x584AC).
   ```
   0005846f: mov eax, dword ptr [0xda43a]
   00058474: dec eax
   00058475: imul edx, eax, 0x19
   00058482: mov dl, byte ptr [eax + 0xf1cc6]
   0005848b: cmp edx, dword ptr [eax + 0x28b]
   ```

[Read] The static table (out/r06), rows by `[0xDA43A]`, the level counter sub_268A1 advances (`inc`, and once more
when it reaches 7, 0x26997..0x269A6):

| Row | Kind:prefix (×5) |
| --- | --- |
| 1 | 0:SK1 1:VM1 2:DR1 2:DR1 2:DR1 |
| 2 | 0:SK2 1:VM2 2:DR2 3:SD1 3:SD1 |
| 3 | 4:SN1 5:GH1 6:WR1 7:MD1 7:MD1 |
| 4 | 8:FR1 9:FT1 2:DR4 12:SR1 13:DS5 |
| 5 | 8:FR2 9:FT2 13:DS1 10:MA1 10:MA1 |
| 6 | 11:CF1 10:MA3 12:SR5 14:ML1 14:ML1 |
| 7, 8 | 14:ML2 15:DL1 13:DS3 6:WR2 6:WR2 |
| 9..12 | empty |

Kind n is code n of the list at 0xF1C86 (0 SK, 1 VM, 2 DR, 3 SD, 4 SN, 5 GH, 6 WR, 7 MD, 8 FR, 9 FT, 10 MA, 11 CF,
12 SR, 13 DS, 14 ML, 15 DL); every static prefix starts with its kind's code. [Inferred] Row n is level Ln: row 1's
SK1, VM1, DR1 are L1's STRU prefixes, row 4's SR1 and DS5 L4's, row 5's DS1 and MA1 L5's, row 6's L6's, row 8's L8's.

[Measured] 478 STRU 0x6C records (464 under a FLAD, 14 under an OBJD), 62 distinct prefixes case-folded (stored in
either case: `sr5`, `SR2`, `Vm2`); with the static table, **72 prefixes can be asked for**; 69 have files. Three have
none: `031` (L5 FLAD 613), `CF5` (4 records, L6 and FIXIT), `DM3` (2, L3); such a talker never talks (3.3). Seven
prefixes have files that no level and no static row names: FR9, GH2, GH3, JK1, TA1, TF1, VT1 (TF1 is "Test Flags"; GH2T
and TF1T put Saycode in column 0, which the game never reads, section 4). (out/r07, r12.)

### 3.2 When a conversation starts: sub_584c6

[Read] Four direct callers (out/r10): 0x488A7 (an AI routine: `random(1,100) < 50`, sub_495c4 true, `[0x16BFA4]` 0;
it marks the object `+0x13 |= 0x40` first), 0x4D054 ("You are too far away." when `[0x3F86FC] > 0x180`, else talk),
0x4D1F1 and 0x4D5DD (each after `sub_4aba1(object, 0x10)`; 0x4D5DD answers "You are too far away." when the float at
0x5E7DB4 exceeds 100.0). In multiplayer (`[0xF219F]` set) the game says "No talking to the locals in multiplayer mode."
(0x5852D..0x5853B) and stops. [Open] what each caller's conditions mean in play.

### 3.3 Opening the files

[Read] 0x584C6..0x586BE:
- The player's sex: `test byte [player + 0x226], 8`: set is `F`, clear `M` (0x584EE..0x58512).
- `strncpy(0x402A22, prefix, 2)` keeps the first two letters (0x585A4..0x585B1), then `sprintf(buf, "%s*.txt", prefix)`
  and a findfirst/findnext walk of **TXT.BSA's directory** (handle `[0x16C268]`, opened at 0x1F228; sub_2e199 and
  sub_2e251 walk the 18-byte records from index 0, so in directory order). Each found name is upper-cased (sub_8982a)
  and its **4th character** decides: the player's sex letter or `B` copies the name to the talkcheck slot, `T` to the
  table slot; anything else is skipped. A later match overwrites an earlier one, **so the last match in directory
  order wins**.
  ```
  000585fe: mov al, byte ptr [ebp - 0x6b]          ; name[3]
  00058601: cmp al, byte ptr [ebp - 0x18]          ; 'M' or 'F'
  00058606: cmp byte ptr [ebp - 0x6b], 0x42        ; 'B'
  0005860e: cmp byte ptr [ebp - 0x6b], 0x54        ; 'T'
  00058624: call 0x75577                           ; strcpy -> table name
  00058631: call 0x75577                           ; strcpy -> talkcheck name
  ```
- No T name or no talkcheck name: return, nothing happens (0x58646..0x58652).
- Both files are loaded whole (sub_13ad8; a `.txt` name goes to the TXT.BSA handle, 0x14699..0x146B2): the talkcheck
  file to `[0x4026B0]`, the table to `[0x4026F0]`. In each, **every tab (9) becomes NUL and every 0x92 becomes `'`**
  (0x5868A..0x586AF, 0x586E7..0x5870C). Nothing else is converted.

[Measured] 160 talk-named entries (`^XXn[TBMF].TXT$`): 76 T, 70 B, 7 M, 7 F, 76 prefixes. One prefix has two
candidates for one sex: ZN1 (ZN1F and ZN1M stand before ZN1B in the directory), so **ZN1B is used for both sexes and
ZN1M, ZN1F are never read**. Every other asked-for prefix has exactly one T and one talkcheck candidate per sex.

### 3.4 The talker's local flag slot

[Read] 0x58711..0x58791: 256 slots of 0x44 bytes at 0x3FD924, keyed by the object's `+0x1D`: the slot holding that id,
else the first free one (`memset(slot, 0, 4)` and the id stored); its address goes to `[0x4026BC]`. A slot is an id
and 8 pairs (flag hash, value). [Inferred] Because the key is the object id, which BS6 numbers per level, two talkers
of different levels with one id would share a slot; slots are cleared with every level change (section 7.4), so this
cannot happen within one level. Confidence: High (read), Medium (the id-per-level remark).

Confidence for section 3: High.

## 4. How the game reads a table (text model)

[Read] The helpers every step uses (out/d01):

| Helper | What it does |
| --- | --- |
| sub_58f86(p, n) | **Column n of p's line**: scan back from p to the byte after the previous CR (`+2`, bounded by the buffer start `[0x4026B4]`), then skip n NUL-terminated fields. Fields end at NUL (a former tab) only, **never at CR**. |
| sub_58ffb(p, n) | = sub_58f86(p, n). |
| sub_59028(p, n) | **Next line**: forward to the next CR, `+2`, then column n. |
| sub_59069(p, n) | **Previous line**: back to a CR, back to the CR before it, `+2`, then column n. No lower bound. |
| sub_590c0(buf, n, word) | **Find**: copy `word` up to the first byte <= 0x20, dropping `"`; make `buf` the scan bound `[0x4026B4]`; from `buf`'s line, the first line whose column n **starts with** the word (sub_870a9 `strnicmp`, ASCII A-Z folded, the word's length). **No end test**: a word no line holds walks past the buffer. |
| sub_5347a(p) | Skip every byte <= 0x20, **NUL, CR and LF included**, so it crosses cell and line ends. |
| sub_1bae9(s) | **Flag hash**: skip bytes <= 0x20, skip one `&`, then `h = rol(h, 4) + upper(c)` while `c > 0x20`. Case-insensitive; the name ends at the first space. |
| sub_870a9(a, b, n) | `strnicmp`, folding A-Z only. |

```
00058f99: mov eax, dword ptr [ebp - 0x1c]
00058f9c: cmp eax, dword ptr [0x4026b4]          ; back to the line start, bounded
00058fa7: cmp byte ptr [eax], 0xd
00058fc1: add dword ptr [ebp - 0x1c], 2
00058fce: cmp byte ptr [eax], 0                  ; then n fields, each to its NUL
0001bb10: rol edx, 4
0001bb13: add edx, ebx                           ; flag hash step
```

So the game's **columns are fixed numbers counted from each line's first byte**: 0 (empty on every row), 1 Saycode,
2 NPC SAY, 3 Replycode, 4 CHECK1, 5 CHECK2, 6 CHECK3, 7 PC REPLY, 8 GoTo, 9 DO THIS ACTION, 10 SET1. Columns 11 and 12
(SET2, SET3) are never asked for: the only column arguments in 0x57F8F..0x5B100 are 1 to 10. The header words are
never read. Talkcheck files use columns 1 and 2 (the "local" / "global" notes in column 3 are never read: sub_58b17
stores its second argument at `[ebp-0x1C]` and never reads it). Confidence: High.

⚠ **Cells that hold CR LF.** [Measured] 20 lines in 6 tables (WR1T 5, KA1T 5, VM1T 3, SK2T 3, SK3T 3, ZN1T 1) are the
continuation of a cell that holds a line break (verse in PC REPLY or NPC SAY, the four-range GoTos of SK2A1D and
SK3A1D). The game's line steps stop at that CR, its column reads do not; section 6.3 gives what that does.

## 5. Where a conversation starts

[Read] 0x58796..0x58998, in this order:

1. **Declare locals** (0x58796..0x587E9): from the talkcheck line (`find(buf, 1, "talkcheck")`), each next line while
   its column 1 is not empty goes to **sub_58b17**: for each word of column 1 (an `and`/`or`/`not` word is skipped and
   the word after it taken whatever it is), copy it without `&`, and if no flag of that hash exists yet, locally or
   globally (sub_5950c), add it to the talker's slot with value 0 (0x58BFA..0x58C51; no bound past the slot's 8
   pairs). So **a name becomes local to this talker exactly when it is not yet a global flag at the talker's first
   conversation**.
2. **talkcheck** (0x587EB..0x5885A): the same lines again; the first whose column 1 evaluates true (sub_58d4e, section
   7) gives the start: its column 2.
3. **talktable** (0x5885C..0x588CD), only when no talkcheck line chose: from the line after `talktable`, **skip as many
   lines as the talker kind's counter**: `[0x401D44 + kind]` for a monster (kind `+0x28B`), always 0 for any other
   talker. The rows are therefore First (counter 0), Second (1), Third (2), Fourth + (3). Column 2 is the start.
   ```
   0005889d: mov eax, dword ptr [eax + 0x24e]       ; (+0x3D)+0x24E = kind +0x28B
   000588a3: mov al, byte ptr [eax + 0x401d44]
   000588ae: cmp eax, dword ptr [ebp - 0x20]
   000588b1: jg 0x588bd                            ; skip one line per count
   ```
4. **GotoRandom** (0x588D5..0x58967), only on the talktable path: when the chosen cell starts with `GotoRandom`
   (10 letters), `r = random(1, 100)` (sub_1d8a3: `lo + rand() % (hi - lo + 1)`, both ends included); the search for
   `random` **starts at the GotoRandom cell itself** (it becomes the scan bound and line start, so the title line
   "Random Talk Tables" above is never met), steps two lines down from the "Random" line (past the "TalkGroup"
   header), then takes the first line whose column-1 range holds r (sub_59168: two
   characters after skipping spaces, `strchr('-')`, two more; `00` means 100; `lo <= r <= hi`); its column 2 is the
   start. No end test: an r no row covers walks on.
5. **The counter** (0x5896F..0x58992): for a monster, `[0x401D44 + kind]` is increased while below 3, on every
   conversation start, whichever path chose. It counts per **kind** (16 counters), not per talker or table.
6. **The start line** (0x589E7..0x58AA3): find the start in the table's column 1; its column 2 is the NPC line. If that
   line, after spaces and `"`, opens with `[`, the game **shows it as one status message** (text from the 3rd
   character, the last 2 removed, 3 when the cell opened with a quote; sub_1d211), frees both files and **opens no
   conversation**.
7. Else the conversation screen opens (sub_58043, section 11) with the NPC line first.

[Measured] 84 talkcheck files, 145 talkcheck lines (out/r20). All 84 talktables read `First, Second, Third, Fourth +`;
GotoRandom stands only on Fourth + (45 files); the other 39 files' random tables are never read. The 45 random tables
hold 240 range rows; **every one of the 45 covers 1..100, no row is shadowed, no row lacks its `-`** (out/r12). Start
slots over all files (talkcheck lines, talktable rows, random rows): 448 open a conversation, 217 are status-line
narration, 11 name a code the T table lacks: 10 in unreachable files and **VM3B's random row 11-20 → VM3A22**, which
VM3T does not hold (L3's VM3 talkers on their 4th+ start, r = 11..20: the find has no end test). (out/r24, r12.)
Confidence: High.

## 6. The row as the game reads it

### 6.1 The NPC line and its replies: sub_5922c

[Read] 0x5922C..0x5944D, each time the screen draws a step:
- Current code `[0x4026DC]` = 0: "Conversation is done. Click exit to continue." and `[ END OF DIALOG ]`.
- Else find the code in column 1 (first match, prefix compare); column 2 is the NPC line, drawn wrapped
  (sub_597db: a line breaks at a space past the width or at `$`).
- **Reply group** (0x59361..0x59409): the reply rows offered are the contiguous run of lines around the found line
  whose **column 3 has, at characters 3 and 4, the same two bytes as the current code's characters 3 and 4**
  (counted from 0, as the code's offsets +3 and +4: in plain words the fourth and fifth characters; SK1A11: characters
  3 and 4 are `A1`, so replies SK1A1A, SK1A1B, ...): walk up while the line above matches, then down while each line matches. Only those two
  bytes are compared: the prefix and the code's last character are not.
  ```
  00059395: mov eax, dword ptr [0x4026dc]          ; the current code
  0005939a: mov dl, byte ptr [eax + 3]
  0005939d: mov eax, dword ptr [ebp - 0x1c]        ; the line's column 3
  000593a0: cmp dl, byte ptr [eax + 3]
  000593a5: mov eax, dword ptr [0x4026dc]
  000593aa: mov dl, byte ptr [eax + 4]
  000593ad: mov eax, dword ptr [ebp - 0x1c]
  000593b0: cmp dl, byte ptr [eax + 4]
  000593f4: call 0x58c66                          ; each matching line, walking down
  ```
  So the three openings SK1A11, SK1A12, SK1A13 share one reply set SK1A1A..SK1A1E.
- **sub_58c66** shows a reply when **CHECK1, CHECK2 and CHECK3 are each true** (columns 4, 5, 6, sub_58d4e each;
  an empty cell is true). Shown replies get slot n: the text pointer (column 7) at `0x401D24 + 4n`, its screen band at
  `0x3FD0E4 + 8n`, n = `[0x4026E0]`. ⚠ Eight slots: a 9th would overwrite the global flag table (0x3FD124) and the
  kind counters (0x401D44). [Measured] The walk visits at most 11 lines (SD1A11..13, VM2A11..13), but at most 5 of
  them can be true at once (3 TRUE, one of each mutually exclusive amulet pair, the rest need names nothing sets).
- `[0x4026C8]`, the talker's title, is line 1's column 2 of the table ("Scamp Oathkin"; empty in GH2T, GH3T, TA1T,
  TF1T), drawn at (0x50, 0x50).

### 6.2 A click on a reply: sub_59bfd

[Read] sub_58359 maps the mouse y `[0xEC0C0]` to a band and calls sub_59bfd(n) (0x583B6..0x583D1), from the reply's
column-7 pointer:
1. **SET1** = column 10; if not empty, sub_595ac sets that flag to true (section 8).
2. **Action** = column 9 counted from the SET1 pointer (VERIFY 2.2; section 6.4), then the `and` chain (section 9).
3. **GoTo** = column 8 (section 10); `end` (3 letters, any case) makes the code 0, tested after a random list's
   pick (0x59D36 after 0x59D31), so an `NN-NN: END` entry would end the conversation (no retail list has one).
4. The screen redraws (sub_58226 → sub_59935 refresh → sub_5922c).

### 6.3 What the CR LF cells do

[Read + Measured, pointer-exact emulation of 6.1 and 6.2 over every Saycode of the 74 standard tables, out/r15]
The reply walk steps by CR; the column reads skip by NUL. So:
- A reply row whose own cell holds CR LF is offered and reads its GoTo and SET1 correctly (its action is moved:
  section 6.4, VERIFY 2.2), **but the walk ends there**: VM1A21..23 lose VM1A2E; SK2A11..13 lose SK2A1E..SK2A1J (after SK2A1D, whose GoTo cell holds CR LF).
- KA1A71 (its NPC SAY holds CR LF) loses KA1A7A and KA1A7B, and the game offers one misread "reply" whose text is
  `Kill AND Drop 20_9260` and whose GoTo reads `KA1A7B`, a code no line's column 1 holds.
- Totals: 934 Saycodes, 1,694 reply offers by the spreadsheet's rows, 1,672 by the game; 1,671 the same, 23 lost, 1
  misread; 7 Saycodes differ, all in KA1T, VM1T and SK2T. These totals leave out five Saycodes that never finish drawing
  (VERIFY 2.1, section 6.4); without them the verifier reproduces them exactly.

Confidence: High.

## 6.4 What the verifier and BS-TALK-VIEW add to sections 6 and 9

- **Five Saycodes whose drawing never ends; one, MA6B61, reachable in play** (VERIFY 2.1) [Read + emulated, not
  run]. When a Saycode line follows an empty line
  (`CR LF CR LF`) and its own column 3 carries the code's characters 3 and 4, sub_59069 returns the same line: back to
  the empty line's CR, back to the previous CR, +2 lands ON the empty line's CR, and sub_58f86 stops at a CR and adds 2,
  giving the Saycode line again. The up-walk (0x59395..0x593CD) has no other exit, so sub_5922c never returns: MA3A91,
  MA5A91, MA6A91, CF4A91, MA6B61. MA3A91, MA5A91 and MA6A91 are only talkcheck targets of bare words (always false).
  MA6B61 is MA6B's `&FayDupe` target, and FayDupe is set by FS1T's FS1A6A, which FS1's conversation offers: an L6 MA6
  talker first spoken to after that reply should hang the game. CF4A91 is CF4B's `&XivEnemy` target; XivEnemy's only
  writer, XM1T's XM1A6B, stands under XM1A61, which no start or GoTo of any table names, so by this walk the CF4
  hang is not reachable in play [Measured, BS-TALK-VIEW m4 and m9 and the review's own scripts: no line of XM1B or
  XM1T names an XM1A6x code; XivEnemy has no other writer in TXT.BSA or BS6.BSA].
- **The action is column 9 counted from the SET1 cell's line** (VERIFY 2.2) [Read]: sub_59bfd reads SET1 as column 10 of
  the reply's column-7 pointer (0x59C0E), then calls sub_59d62 with that pointer and edx 1, which reads column 9 from it
  (0x59D82). A line break in cells 7 to 9 moves the action: WR1A2D runs `TRUE` (line 17) instead of `Kill AND
  WraithMeltSFX`, VM1A2D `&WearAmuletD`, ZN1A5A `TRUE`, KA1A7A nothing; SK2A1D and SK3A1D read CHECK text. GoTo and
  SET1 are read right.
- **Short rows shift the action and SET1** (VERIFY 2.3): DN1T rows with ten tabs leave the SET1 pointer on the CR, so
  SET1 is the next line's first word (sub_1bae9 skips CR, LF and NUL: DN1A9A sets `DN1A9B`, DN1A9B `DN1A01`, DN1A0A
  `DN1A0B`, DN1A0B `DN1B11`) and the action is the next line's column 9 (DN1A9A and DN1A0A run MONSTERWANDER_120, DN1A9B
  and DN1A0B nothing). BS-TALK-VIEW m5 over every reply row: 10 rows whose click reads another action than their own
  cell, 4 whose SET1 differs, exactly these. DN1A91 is a female player's start only (DN1F's first talkcheck line;
  DN1M's starts DN1A01).
- **ZZ1T's last line** (VERIFY 2.4) ends the file before its column 10: SET1 and the action are read from memory after
  the loaded buffer (sub_13ad8 allocates the file size). Whether ENDFRAME runs there is not settled. It is the only
  reply row of the 76 tables whose SET1 lies past the file (m5); the Records view says so instead of comparing its
  action.
- **Four reply rows with an empty Replycode** are never offered and end their group's walk (VERIFY): SK1T after SK1A2D
  ("Rishaal summons me..."), FR1T after FR1A5A, SA1T after SA1B4A, SR5T SR5A31.
- **A verb's one-word first argument (`_n`, `_word` or ` n`) before AND swallows the next verb** (BS-TALK-VIEW m6)
  [Read: 0x59E70..0x59F49; measured over every Replycode line by m6 and the review's own census]. The first-argument
  path (0x59E70..0x59E8C) reads arg1 without moving the pointer, so the second-argument scan (0x59ECF..0x59F49) steps
  one byte, skips the argument's word, finds a space, reads arg2 as atoi of the next word and skips it: in `Teleport_0
  AND Summon VM_2` that word is AND, the chain then meets "Summon", not "and", and SUMMON never runs. Retail: ZN1T's
  ZN1A2B, ZN1A3B, ZN1A4A, ZN1A4B, ZN1A8A, ZN1A0A and ZN1B2A (all reachable), TA1T's `Kill_Wraith AND WraithMeltSFX`,
  SV1T's `Health_2 AND ...`; no retail cell has the ` n` form. A code argument (`Command SK_4 AND MONSTERRALLY_2`)
  moves the pointer one byte first and the scan then takes `_4`, so its chain works. The read's and the verifier's verb
  counts count both verbs of these cells.
- **A verb whose argument scan reaches the end of the file still runs** [Read: no path from 0x59DD7 skips the dispatch
  at 0x59F4B; Inferred: the read past the buffer does not fault]: the dispatch does not wait on its arguments, which
  are then read from memory past the buffer. Eight retail reply rows meet the file's end while their
  last verb's arguments are read (BS-TALK-VIEW m6's first pass: SK1B4A, WN1B5A, SD1B6A, WR3A6A, VM1A5A, SV1S2YEA,
  PB1A8C's second verb, and one in GH2T); the verb runs, its arguments are not known.
- **A reply walk past the last line** reads past the loaded file (sub_59028 has no end test): 22 of the steps the
  conversations reach do so (m4). What lies there is not in the file; the replies before it stand.
- **Static rows 9 on** (VERIFY 1) hold kind 0 and an empty prefix: a kind-0 (SK) monster with the counter at 9 or more
  searches `*.TXT` and opens VM3B with MA6T. Whether the counter reaches 9 with an SK monster present is not settled.

## 7. CHECK grammar and evaluation

### 7.1 Grammar: sub_58d4e

[Read] 0x58D4E..0x58F12, on one cell:
- An empty cell is **true** (0x58D77..0x58D83). Otherwise skip leading bytes <= 0x20 (⚠ crossing NUL, so a cell of
  spaces only would run into the next cell; none in retail) and read words to the cell's NUL:
- A word starting with `&`, or with `true` (4 letters, any case), is an **operand**: drop the `&`; it is true when it
  starts with `true`, else it is the flag's value (sub_59457).
- Otherwise the word is an operator by prefix: `or` (2 letters) → op = OR; `and` (3) → op = AND; `not` (3) → negate
  the next operand. **Any other word is skipped and has no value.**
- `v ^= 1` when negated; then result = v when no operator has been seen, `v && result` after AND, `v || result` after
  OR. **Strictly left to right, no precedence, no parentheses**; an operand with no operator before it replaces the
  result while no operator has been seen, and combines by the last operator seen after that.
- Initial result 0: a cell of skipped words only is **false**.
```
00058d9f: cmp byte ptr [eax], 0x26               ; '&'
00058dac: mov edx, 0xd6ae9                       ; "true", 4 letters
00058de8: call 0x59457                           ; flag value
00058e0d: xor dword ptr [ebp - 0x20], 1          ; not
00058e7b: mov edx, 0xd6ae2                       ; "or"  -> op 0
00058e9a: mov edx, 0xd6ade                       ; "and" -> op 1
00058eb9: mov edx, 0xd6ae5                       ; "not" -> negate
```
A reply needs CHECK1 AND CHECK2 AND CHECK3; a talkcheck line needs its column 1.

`[[` is not a CHECK token: it marks NPC narration (sections 5.6 and 11).

### 7.2 The data against the grammar

[Measured, reachable tables, reply lines and talkcheck lines, out/r26]

| Token | Code | Reachable data |
| --- | --- | --- |
| `&name` operand | 0x58D9F | 219 in CHECKs, 138 in talkchecks |
| `true` operand | 0x58DAC | 1,139 (all `TRUE` but one `true`) |
| `and` | 0x58E9A | 31 (`AND`, one `and`) + 3 in talkchecks |
| `or` | 0x58E7B | 9 (`OR`) |
| `not` | 0x58EB9 | 18 (`NOT`) |
| empty cell (true) | 0x58D77 | 2,690 of 4,014 cells |
| word with none of these (skipped) | 0x58ED1 | **6 in CHECKs, 8 in talkchecks** |

Every token the code accepts occurs in the data; the data's only words outside the grammar are bare flag names
without `&`:
- **Always false (the cell holds nothing else):** DG1T DG1A1A `PCFemale`, DG1A1B `PCMale`; DR4T DR4A2B `PCMale`,
  DR4A2C `PCFemale`. These four replies are never shown.
- **The gender test is lost:** CV1T CV1A2C `&Journal AND PCFemale`, CV1A2D `&Journal AND PCMale` read as `&Journal`
  (which has no writer, 7.3, so both stay hidden anyway).
- **Talkcheck lines that never fire:** SK1M and SK1F `SKNoTalk` and `ScampMad`; MA3B `FayEnemy`; MA5B, MA6B
  `FayvEnemy`; XM1B `XivAlly` (8 lines).

Confidence: High.

### 7.3 What a flag reads

[Read] sub_59457 (0x59457): the talker's 8 local pairs first (`[0x4026BC] + 4 + 8i`), then the global table 0x3FD124
(pairs, count `[0x4026D8]`); absent is false. Its writers:

| Source | Code | Values |
| --- | --- | --- |
| Talker-local, declared by the talkcheck file | sub_58b17 (section 5.1) | 0 when declared |
| SET1 of a chosen reply | sub_595ac via 0x59C32 | 1 (local if declared there, else global, created if new) |
| A level object used | BS6 STRU kind **0x77** (a flag name, `&` optional) hashed into 0x168A5C/0x168A60 by 0x24D7E..0x24DFD; sub_53ba7 → sub_59755 at 0x53CAC sets it global 1 | 1 |
| Built-in inventory flags | sub_59935 from the table at 0xF185C (26 records of 0x29 bytes) | recomputed |
| `PCMale`, `PCFemale`, `SkelServe` | sub_5ae3d → sub_5ae82 | recomputed |

**The built-in table** (out/r08): each record holds `(type a, id b)` and an optional second `(c, d)`, a name at +0x10
and bit 0 of +0x28 to negate. A check is "the player's container `[[0x16BFB8] + 0x35]` holds an item of type a" when
b = -1 (sub_22782), else "of type a and id b" (sub_2292d); both pairs must hold. A record with no name ANDs into the
next named one.

| Flag | Item test |
| --- | --- |
| Tayem / Cess / Payem / Iya | (31, 9020)&(31, 9046) / (31, 9003)&(31, 9029) / (31, 9016)&(31, 9042) / (31, 9009)&(31, 9035) |
| WearAmuletD, M, R, Z, W, H, O, U | (31, 9004)&(31, 9030); 9013&9039; 9018&9044; 9026&9052; 9023&9049; 9008&9034; 9015&9041; 9021&9047 (all type 31) |
| WarAxe / Dagger / Reiver / NotReiver | (6, 9412) / (0, 9405) / (3, 8011) / not (3, 8011) |
| Case / InvVoidguide1 | any type 40 / any type 30 |
| Scourge / Pauldron | (7, 2017) / (26, 1011) |
| Armor / NotArmor | all of (24, 5010) (25, 5011) (26, 5012) (27, 5013) (28, 5014) (29, 5015) / not all |

[Read] `PCMale` = player `+0x226` bit 3 clear, `PCFemale` = set; ⚠ **`SkelServe` is forced to 0 on every refresh**
(0x5AF5A..0x5AF6F). The refresh runs at every talk step (0x58089, 0x58243) and in the main loop whenever `[0x16BF84]`
is a multiple of 60 (0x1341E..0x13437, `idiv` by 0x3C), so the SN1T replies set `&SkelServe` but `&ReadBook AND &SkelServe` (SN1A1D, second
line) can never show and `... AND NOT &SkelServe` always can. [Inferred] The item tests read the container, so
"WearAmulet" means "carries", as TF1T's own notes say ("Inventory Check: 9013 & 9039"); TF1T's note "30_10000" for
InvVoidguide1 differs from the code's "any type 30".

[Measured] 136 distinct flag names are tested in reachable tables: 95 have a SET1 writer, 25 are built-in, 5 have
only a level object (STRU 0x77: ChimereJournal on YAGA, readbook and restbook on L2 and L12, cogpage on L1, Mischief
on L3), and **11 have no writer at all, so they are always false**: CallToView, DohtAmulet, GatanasName, GemReady,
ImagoAlly, Journal, RathineName, TalchelmDone, TalchelmMad, WonshalaName, ZenaideName (out/r26). Some causes: a
spelling mismatch (DT3T sets `&TanchelmDone` / `&TanchelmMad`, the DT3M and DT3F talkchecks test `Talchelm...`); a
second name in a SET1 cell (8 cells name two or three flags; only the first is set, section 8); GemReady stands in
column 10 of a Saycode line (GV2T), which is never read.

### 7.4 Lifetime

[Read] sub_43cfd zeroes the global count `[0x4026D8]` and calls sub_5acf2, which clears the 256 local slots (0x4400
bytes at 0x3FD924) and the 16 kind counters (0x401D44); its callers are 0x13626, 0x26A38 (inside sub_268A1, **the
level advance**, right after the counter step above), 0x304D7 and 0x3E647. So **every talk flag and every
First/Second/Third count lasts one level**. The tables are written and read back by sub_5aa46 (called from 0x30D4C)
and sub_5ab76 (from 0x30A5F). [Inferred] 0x304D7 and the two save calls sit in the save-game code (the string
"Invalid save game format." is referenced at 0x30502), so a loaded game resets, then restores its saved flags. [Open]
what 0x13626 and 0x3E647 are (a new game is the likely one). Confidence: High (read), Medium (the callers' meaning).

## 8. SET

[Read] Only **SET1 (column 10)** is read, only on a reply the player clicks (0x59C0E..0x59C32), and only through
sub_595ac: hash the cell's first word (spaces skipped, one `&` dropped, ended by a space) and set that flag to **1**:
the talker's local pair when the slot has that hash, else the global one, appended when new. Nothing in the talk code
sets a flag to 0 or reads SET2/SET3. A cell `&A AND &B` sets A only; `NOT &Mischief` (TF1T) sets a flag named `NOT`.

[Measured] Reachable reply lines: SET1 non-empty 360 times (the verifier counts 357 cells), SET2 once (VERIFY 4: SK2B8A `&Voidguide`), SET3
never. Eight
SET1 cells name more than one flag: FR1B5A `&JacielName AND &DeyaniraName`, FS1B3A `&FayMad AND &FayVsXiv`, RL1A1A
`&VoidGuide AND &NoRishDeal`, DR4A9A `&FaydraName AND &XivilaiName`, ZN1A6A and ZN1A7A `&ZenaideTwo AND &Voidguide`,
ZN1A9A `&ZenaideTwo AND &GatanasName AND &VornName`, SK1B2A (in SK2T) `&Voidguide AND &ScampNice`. Names that only a
later word or SET2/SET3 would set: DeyaniraName, FayVsXiv, GatanasName, VornName (out/r25). Seven SET1 names are set
but never tested: FRBrag, GatanasMad, GatanasNice, ScampOath, SKNoTalk (tested only bare, 7.2), TanchelmDone,
TanchelmMad. Confidence: High.

## 9. DO THIS ACTION

### 9.1 Parsing: sub_59d62

[Read] 0x59D62..0x5A41B:
- The verb is copied to the scratch buffer 0x1111C4 up to NUL, `_` or a byte <= 0x20, **without a terminator**; each
  test is `strnicmp(buffer, VERB, its own length)`, in the order of the table below. So a verb matches by prefix of the
  tested length: `HealthHalf,` is HEALTHHALF, `Teleport120` is TELEPORT, `Kill_Aman` is KILL.
- Then sub_5347a skips spaces **and NULs**. For SUMMON, COMMAND, COMMANDALL: arg1 = the index of the two-letter code
  that the next two characters match (0x59E2C..0x59E6B), then one character is passed. For the rest: `_` or space →
  arg1 = atoi of what follows; a digit → arg1 = atoi.
- Unless at `AND`: step past one character and the word, and `_` or space → arg2 = atoi of what follows
  (0x59EAC..0x59F49).
- ⚠ arg1 and arg2 are stack locals with no initial value: an argument the cell does not write is whatever was there.
- The chain (sub_59bfd 0x59C47..0x59C99): skip spaces and NULs; while the text there starts with `and` (any case):
  step 4, skip, parse the next verb from there.

### 9.2 The verbs

[Read] Handlers in test order. "Talker" is `[0x4026AC]`; `+0x26F` is the monster's AI state, `+0x267` its team.

| Verb (length tested) | Test at | Effect |
| --- | --- | --- |
| DROPREADYWEAPON (15) | 0x59F4B | if the player has a ready weapon (`+0x260`): drop it (sub_5134a) and say "You comply and drop your weapon on the ground." |
| PCATTACK (8) | 0x59F95 | **nothing** (jumps to the end; `_100` ignored) |
| MONSTERATTACK (13) | 0x59FB1 | talker state = 8 |
| MONSTERWANDER (13) | 0x59FDD | talker state = 0xE |
| MONSTERFLEE (11) | 0x5A009 | talker state = 0xE |
| MONSTERRALLY (12) | 0x5A035 | sub_5a615(talker+7, talker kind, **4**): 4 monsters of the talker's kind created (sub_47b33, then sub_4555e); `_n` ignored |
| MONSTERWAIT (11) | 0x5A06F | talker state = 0xD; `_n` ignored |
| MONSTERSEEK (11) | 0x5A09B | talker state = 8 |
| MONSTERGUARD (12) | 0x5A0C7 | **nothing** |
| MONSTERLEAD (11) | 0x5A0E3 | **nothing** |
| HEALTHHALF (10) | 0x5A0FF | player `+0x66` >>= 1 (sar), then sub_43996 |
| PAINSFX (7) | 0x5A129 | **nothing** |
| KILL (4) | 0x5A145 | `[0x40269C]` = talker: hidden (`+0x14 |= 2`) when the conversation ends (0x581DB..0x581E9) |
| PCTEAM (**4**: `PCTE`) | 0x5A16C | talker team = player team (`+0x22A`) |
| PCTEAMALL (4) | 0x5A1A0 | **unreachable**: PCTEAM's 4-letter test takes it first (would set the team of every monster of kind arg1, sub_5a58e) |
| SUMMON (6) | 0x5A1C8 | sub_5a615(talker+7, arg1, arg2): arg2 monsters of kind arg1 |
| COMMANDALL (10) | 0x5A1F8 | every type-0x12 object of kind arg1 under the root `[0x16BFCC]`: state = arg2 (sub_5a507) |
| COMMAND (7) | 0x5A220 | talker state = **arg2** (the number after the code: `Command SK_4` → 4) |
| PUT (3) | 0x5A24C | sub_5a791(`[0x16BFB8]`, arg1, arg2): an item of type arg1, id arg2 (types 0x20/0x15 sub_522d7, 0x1F sub_52384, id 10000 sub_521ab, else sub_5261a), dropped to the floor under its position |
| DROP (4) | 0x5A279 | as PUT, then moved to the talker's position (`+7`, 12 bytes) and to the floor (sub_2ba21 - 8) |
| TAKE (4) | 0x5A31C | the player's first item of type arg1, id arg2 (sub_5a976 walk, sub_5a8a2) hidden and unlinked |
| DIALOGLINK (10) | 0x5A349 | for every entry of the STRU 0x68 list (object id at 0x100BE4, value at 0x100BE8, count `[0x16BF10]`; filled by the BS6 loader) whose value is arg1: find the object by id under `[0x16BFCC]` (sub_22c77) and call sub_4aba1(object, 0x10), the call three talk-start sites make before talking (0x5A693..0x5A6C5). Retail: one STRU 0x68, INDAGON FLAD 99 (`jaciel`), value 13; one cell `DialogLink_13` |
| ENDFRAME (8) | 0x5A36E | ends the conversation, plays `chop2.smk` (sub_1ed0a with arg1) until done, sets `[0x16BF60]` and `[0x16BFB4]` |
| TELEPORT (8) | 0x5A3D4 | arg1 0: talker hidden; else hidden and queued (8 slots at 0x100B84) to reappear after arg1 seconds (sub_5a41c; sub_5a49b clears the mask when the clock passes) |
| anything else | | nothing |

[Inferred] AI states: 8 attack (MONSTERATTACK and MONSTERSEEK), 0xD wait, 0xE wander or flee, 4 as `Command SK_4` and
`Command DR_4` use it, 13 as `Command SR_13`. [Open] what each state does in the AI, where sub_47b33 places a created
monster, whether PUT's item lands in the player's container (it is created against `[0x16BFB8]`, the container that
DROPREADYWEAPON and the item tests use).

### 9.3 The data against the verbs

[Measured, reachable reply lines, out/r27] 371 action cells (325 one verb, 33 two, 10 three, 3 six). Verbs by handler:
MONSTERATTACK 161, PCTEAM 49, PUT 37, TELEPORT 32, SUMMON 24, KILL 21, HEALTHHALF 15, COMMAND 13, PAINSFX 13,
MONSTERFLEE 9, DROPREADYWEAPON 8, DROP 8, ENDFRAME 8, MONSTERWANDER 6, MONSTERWAIT 5, MONSTERRALLY 3, TAKE 2,
DIALOGLINK 1, PCATTACK 1. **No handler takes 23 verbs** (VERIFY 5: 24 over all 375 stored
cells, WR1A2D supplying a sixth WraithMeltSFX; what the game executes differs again, section 6.4), so they do nothing: `MonsteraAttack` 11 (MA3T and others:
the Herne do not attack), `WraithMeltSFX` 5, `UNEQUIPARMOR` 2, `PleasureSFX` 2, `MonsterAtttack` 1, `Health_2` 1,
`FeebleDelay_120` 1. Code verbs no reachable cell uses: PCTEAMALL, COMMANDALL, MONSTERSEEK, MONSTERGUARD, MONSTERLEAD
(the last three stand only in TA1T, unreachable).

Traps the data meets [Read + Measured]:
- `Command 13` (DS3A2A..C): no code matches `13`, arg2 is never written, so the state is a stack leftover.
- `SummonVM_2` (SM1A1B, SM1A3A): the verb copy stops at `_`, `SummonVM` is SUMMON by its 6 letters, then `_2` matches
  no code: kind and count are leftovers.
- `Teleport120`, `TELEPORT` with no number: arg1 is a leftover (Teleport120 stands only in TA1T).
- `HealthHalf, PainSFX`: one verb (no `and`), PAINSFX does nothing anyway.
- After the last verb, the parser skips NULs and line ends into the following cells; 5 retail cells then meet a word
  starting `and` and run one more "verb" from the next line's CHECK text or NPC text (VM2A1D, VM2A1F, VM2A1G, VM1A1E,
  MA4A8A: `NOT`, `&WearAmuletM`, `&WearAmuletD`, `in`), none a known verb, so nothing happens (out/r12).
- ⚠ The unterminated verb buffer: a shorter verb after a longer one in one chain is matched against the old buffer's
  tail (`DROP` after `DROPREADYWEAPON` would read as DROPREADYWEAPON). No retail chain has that order.

Confidence: High for the dispatch; Medium for the effects named through sub_47b33, sub_5a791 and the AI states.

## 10. GoTo, GotoRandom and END

[Read] sub_59bfd 0x59C9B..0x59D4E, on the GoTo cell (column 8):
- **Random list**: when the cell holds `:` (strchr), r = random(1, 100); start 5 bytes before the first `:`; for each
  `NN-NN:` entry (sub_59168, `00` = 100, both ends included, first match) step 6 and skip spaces; on a match the
  code after it is the next step, else skip the code and try the next entry. Spaces and line ends between entries are
  skipped (so SK2A1D's and SK3A1D's four entries on four lines work).
- **END**: a cell starting with `end` (3 letters, any case) ends the conversation (`[0x4026DC]` = 0).
- **Anything else** is a Saycode, found in column 1 by prefix compare from the first line. ⚠ An empty cell is a
  non-null pointer to an empty word, and an empty word matches line 1 (the title line).
- **GotoRandom** is not a GoTo: only the talktable path reads it (section 5.4). A GoTo cell or a talkcheck target
  `GotoRandom` would be looked up as a Saycode.

[Measured] Reachable reply lines (1,338): GoTo a Saycode 704, END 608, random list 23, empty 3 (the CR LF cells).
The 23 random lists (CF1T..CF4T, MA3T..MA6T, DL1T, SK2T, SK3T) all cover 1..100 and all their codes exist (out/r23);
19 split 50/50, MA3A1D in thirds, SK2A1D and SK3A1D in quarters. Every Saycode GoTo of a reply the game can offer
resolves except the KA1T misread one (section 6.3) (out/r15). Confidence: High.

## 11. Animation and voice

[Read] sub_58043 (talk screen start) is given the two-letter code: for a monster (type 0x12), **the kind's code from
0xF1C86** (0x58ADF..0x58AF6); for any other talker, the first two letters of its prefix (`0x402A22`, strncpy of 2,
0x58AFD). Then:
- sub_5a6d6 counts `XXtalk0?.flc` and `XXwait0?.flc` in FLC.BSA (`[0x4026CC]`, `[0x4026E8]`).
- The first animation is `XXtalk00.flc` (`sprintf("%2stalk00.flc")`, 0x580C2..0x580CE); each step (sub_58226 with
  event 1) plays `XXtalk%02d.flc` with `random(0, talk count - 1)` while the voice is playing (sub_1cf89), else
  `XXwait%02d.flc` with `random(0, wait count - 1)`.
- sub_5adf2: when `[0x16FFCE]` is set, the 7th character becomes `9` (`XXtalk9n.flc`) if such an entry exists, else
  back to `0`.
- **Voice**: on the first draw of a step whose NPC line does not open with `[[`, sub_1ce6a plays `<Saycode>.WAV` (the
  code up to a space, quotes dropped, `.WAV` appended; 0x1CE9F..0x1CEE1); with no sound or no file it counts 4 s
  (`clock + 0xFA0`). The codes `jm1a11` and `jm1a21` are never voiced (0x59314..0x59344). [Read] The executable names
  `%sBATSPIRE\waves.bsa` (string only; the open is not traced).

[Measured] FLC.BSA (163 FLC, out/r10): talk/wait sets for CF CH CV DK DL DR DS FR FS FT GH GV IM JM MA MD ML RL SA SD
SK SM SN SR VM WN WR XM ZN ZZ; DK, FS and JM also have `9n` sets. Every monster kind's code has a set. Talk prefixes
whose first two letters have no set: DG, DM, DN, DT, KA, PB, SV (and the unreachable TA, TF, VT, JK); [Inferred] those
talkers are monsters (Dremora, wraiths, a Seducer), so their animation is their kind's. WAVES.BSA (CD, 775 entries,
out/r11) holds `<Saycode>.WAV` names under 66 talk prefixes (CH1 54, JM1 24, SK2 21, ...) and one `NAM...` entry. Confidence: High (names and
choice), Medium (the voice archive path).

## 12. The end of a conversation

[Read] sub_5817e: frees both files, hides `[0x40269C]` when KILL set it, and when the animation code is `ZZ` sets the
player's `+0x2DA` to clock + 3,000 ms (0x581ED..0x58216). sub_58324 (no direct caller; a handler) ends the talk when
there is no reply or no code.
sub_5abf0 keeps every NPC and chosen PC line in a history (0x3FCEA4, count `[0x4026A4]`) that the screen pages back and
forth (sub_5ac93, sub_5acc0). Confidence: High (read), Low (what `+0x2DA` does).

## 13. Census against the code (summary)

| Measure | Count | Source |
| --- | --- | --- |
| TXT.BSA entries / talk-named | 254 / 160 (76 T, 70 B, 7 M, 7 F) | r04, r12 |
| Prefixes asked for / with files / without | 72 / 69 / 3 (031, CF5, DM3) | r12 |
| Prefixes with files no level asks for | 7 (FR9, GH2, GH3, JK1, TA1, TF1, VT1) | r12 |
| T lines after the header, non-blank | 1,520 (BMT's count too) | r22 |
| Column-1 cells / Saycode-shaped / distinct per table | 947 / 936 / 934 | r22 |
| Reply lines (tab-led, column 3 set): all / reachable | 1,414 / 1,338 | r22, r27 |
| Lines continuing a CR LF cell | 20 in 6 tables | r22 |
| Talkcheck lines / never true | 145 / 8 | r20, r26 |
| Random tables read / range rows / gaps | 45 / 240 / 0 | r12 |
| Start slots: conversation / status line / missing code | 448 / 217 / 11 (1 reachable: VM3A22) | r24 |
| CHECK tokens outside the grammar (reachable) | 6 (+8 talkcheck) bare names; none the other way | r26 |
| Flag names tested / with no writer | 136 / 11 | r26 |
| SET1 cells / multi-flag / SET2 non-empty | 360 / 8 / 1 (VERIFY 4) | r12, r25 |
| Action cells / verbs no handler takes | 371 / 23 (VERIFY 5: 375 / 24 over all stored cells) | r27 |
| Reply offers differing from the spreadsheet | 7 Saycodes (23 lost, 1 misread) | r15 |

## 14. Confidence by item

| Item | Confidence | Basis |
| --- | --- | --- |
| Prefix from STRU 0x6C, else the static table | High | read 0x583E1, 0x24A9F; measured 478 records |
| File choice (4th letter, last match wins, sex bit) | High | read 0x585FE..0x58631; ZN1 measured |
| Tab → NUL, 0x92 → `'`, fixed columns, CR lines | High | read |
| talkcheck → talktable (per-kind counter) → GotoRandom | High | read; 45/45 tables cover 1..100 |
| `[` start = status line | High | read 0x58A1B..0x58A80 |
| Reply group by code characters 3 and 4 | High | read 0x59395..0x593ED; emulated over 934 codes |
| CHECK grammar | High | read 0x58D4E; every token class met in data |
| Flag scopes, built-ins, lifetime | High | read; callers' meaning Medium |
| SkelServe forced false | High | read 0x5AF69 |
| SET1 only, set to 1, first word | High | read 0x59C0E, 0x595AC; columns 11/12 never requested |
| Verb dispatch and parse | High | read 0x59D62..0x5A405 |
| Verb effects through other routines | Medium | handlers read, the routines they call not |
| GoTo (Saycode, END, random list) | High | read 0x59C9B..0x59D4E; 23/23 lists cover |
| Animation names, voice names | High | read; FLC directory measured |
| Row n of the static table is level Ln | Low-Medium | inferred from content |

## 15. Unread

- What the four talk-start callers' conditions mean in play (0x488A7, 0x4D054, 0x4D1F1, 0x4D5DD), sub_4aba1, and
  what `[0x401D54]` (sub_11c88 refuses the talk when set) is.
- The monster AI states (`+0x26F`: 4, 8, 0xD, 0xE, 13) and the team field `+0x267`.
- sub_47b33 and sub_4555e (where SUMMON and MONSTERRALLY's monsters appear); sub_5a791's item constructors and where a
  PUT item ends up; sub_22c77 / sub_4aba1 for DIALOGLINK.
- sub_53ba7's full trigger (which "use" of an object sets its STRU 0x77 flag; the 0x100FE4 branch with STRU 0x66).
- The exit button path when a node offers no reply; how CR and LF draw inside a reply text (sub_597db).
- The callers 0x13626 and 0x3E647 of the reset sub_43cfd; `[0x16FFCE]` (the `9n` animation switch).
- The voice archive open (`%sBATSPIRE\waves.bsa`) and sub_13ad8's search order.
- The player `+0x2DA` timer after a ZZ conversation.
- The CD's GAME.EXE talk code (a different build).
- TALKCHK.EXE inside TXT.BSA (a checker by its name) was not opened.

## 16. What BMT does with it

- Core (Core/Formats/Battlespire, package BS-TALK-VIEW): BattlespireTalkText (the helpers of section 4, pointer for
  pointer, null where the game reads past the file), BattlespireTalkCheck (7.1, with the verdicts BMT can decide: an
  empty cell or TRUE always true, bare words always false, SkelServe 0), BattlespireTalkAction (9 and 6.4),
  BattlespireTalkGoTo and BattlespireTalkSet (10, 8), BattlespireTalkStep and BattlespireTalkReply (6),
  BattlespireTalkConversation and BattlespireTalkFiles (3.3, 5), BattlespireTalkInstall (3.1, 7.3: talkers, the static
  table, the built-in flags, the flag census). Every defect above is data there, never repaired.
- Records (Explore > Data > Records): a BTXT talk table's rows by these column numbers with what a click reads where it
  differs; a talkcheck file's starts in the game's order with their outcomes; a BLVL's talkers linked to their tables
  and its STRU 0x77 objects (reference/battlespire.md, "Record views and links").
- Explore > Data > Dialogue and `dialogue tree` / `dialogue stats` (package BS-TALK-VIEW-2): BattlespireDialogueView
  projects BattlespireTalkInstall onto the Dialogue tab (a node per conversation, its starts in section 5's order, its
  steps in walk order, a reply topic per reply line), the defects of 6.3 and 6.4 shown as the game behaves: a start
  whose code no line holds and a step whose drawing never ends as notes; in a step's Details, the replies a line break
  loses and a reply row with no Replycode, never offered; in a reply's Details, the action read from the SET1 cell's
  line and the rest of a cell whose chain stopped ("Summon VM_2" of `Teleport_0 AND Summon VM_2`: it never runs). A
  flag of 7.3 that nothing writes reads 0, as SkelServe does: CV1A2C and CV1A2D are never shown ("nothing sets
  Journal").
