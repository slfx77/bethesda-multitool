# Localized strings in record views (Fallout 4, Fallout 76, Skyrim): which table a field reads, and whose

2026-10-29. Read in the 2019 Fallout4.exe 1.10.155 with its full PDB (`Sample/DebugSymbols/Fallout 4 (PC)/`, image A,
base 0x140000000) by an investigator, then checked claim by claim by an independent verifier with its own TPI walk, PE
loader, capstone listings, RTTI finder, BA2 and string-table readers and streaming ESM walker; the rule was transferred
to the Steam Fallout4.exe (image B) by RTTI vtable slot and identical instruction runs. The investigator left listings
and measurements but no report, so the claims below are the verifier's restatements (NG-LSTRINGS `verify/VERDICT.md`):
its CONFIRMED claims are the facts here, and its PARTIAL and unverified ones are stated approximations or Open items
(sections 6 and 7). Every address without a prefix is in image A. Labels: Read (the exe's code or data), Measured
(counted in the retail plugins and tables), Inferred, Assumed, Open.

## 1. Summary

A localized plugin (TES4 flag 0x80) stores a 4-byte string id in each localized field, and the text lives in three
tables beside it: `.STRINGS`, `.DLSTRINGS` and `.ILSTRINGS`. Which table a field reads is the engine's LOADER CLASS,
not the subrecord signature: TESResponse::ResponseText (INFO NAM1) reads `.ILSTRINGS`; TESDescription (DESC of the
records whose Load calls LoadDescriptionData, and BOOK CNAM) and TESQuestStageItem::LogEntry (QUST CNAM) read
`.DLSTRINGS`; every other localized string reads `.STRINGS`, LSCR DESC and DOOR CNAM included. Each id resolves against
the tables of the plugin that holds the record, with no master fallback. Id 0 is the empty string, and an id the table
does not hold is the engine's literal `LOOKUP FAILED!`.

Before NG-LSTRINGS, BMT's record views printed `<lstring #N>` for every nested localized field. Since then the schema
decoder resolves them through each plugin's own tables (section 8).

## 2. Which table: the loader classes (R1, R2, R8; Read)

- Fallout4.pdb's TPI types 38 members as a localized string: 35 BGSLocalizedString (`.STRINGS`), 2
  BGSLocalizedStringDL (`TESDescription::DescriptionText` +16 and `TESQuestStageItem::LogEntry` +16) and 1
  BGSLocalizedStringIL (`TESResponse::ResponseText` +0). `TESLoadScreen::LoadingText` +48, both TESObjectDOOR texts
  (AltOpenText +264, AltCloseText +272) and every BGSTerminal string member are BGSLocalizedString (R1).
- The call sites, by the chunk tag compared before each loader call (R2; its kind table is CONFIRMED, only its count
  of direct TESFullName::LoadFullNameChunk sites is corrected, 45 and not 52):
  - DL: BGSMessage::Load `cmp eax,'DESC'` 0x1404b4f9d, then LoadDescriptionData(this+0x30) 0x1404b5047;
    TESObjectBOOK::Load DESC 0x1403362b4 to 0x1403363bf (this+0xE8) and `sub ecx,'CNAM'` 0x140336530 to 0x1403365ee
    (this+0x190, a second TESDescription); TESQuest::Load `cmp eax,'CNAM'` 0x1405d4cd2, then LoadLogEntry 0x1405d54f7
    (`add rcx,0x10; jmp` the DL LoadChunk); DESC through LoadDescriptionData in WEAP, ARMO, AMMO, OMOD, PERK, CLAS,
    RACE, SHOU, AVIF and COLL.
  - IL: TESTopicInfo::Load `cmp eax,'NAM1'` 0x14061fb00, then TESResponse::LoadResponseText 0x14061fb6d (a `jmp` to
    the IL LoadChunk).
  - STRINGS: INFO RNAM (jump-table entry 14, 0x14061ff0b, then the STRINGS LoadChunk at 0x14061ff1b); TESLoadScreen
    DESC 0x1404df9a8 to 0x1404df9bc; TESObjectDOOR CNAM 0x14033b4fc and ONAM 0x14033b4ce; MESG NNAM and ITXT, FACT
    MNAM and FNAM, AVIF ANAM, RACE FMRN and MPPN, PERK EPF2, TERM NAM0 and RNAM, NPC_ ATTX, ACTI ATTX and RNAM, MGEF
    DNAM, LVLI and AMMO ONAM, BPTD BPTN, REGN RDMP, WOOP TNAM, and GMST DATA behind DefaultReadSetting 0x140254dcc.
- The Steam exe (R8; Read in B): BGSMessage::Load is vtable slot 9 in both images (A 0x1404b4f00, B 0x14058c750; 74 of
  74 slots); its DESC block calls B 0x14030ed70, whose 32 instructions equal A's LoadDescriptionData, which calls B
  0x140351a80, equal to A's DL LoadChunk (29 instructions). INFO NAM1 goes to B 0x140693970, a `jmp` to B's IL
  LoadChunk 0x140351ee0; TESQuest::Load calls B 0x140683530 (`add rcx,0x10; jmp 0x140351a80`); TESForm slot 24 in B
  is 0x140262470, GetFile(-1).

## 3. Whose tables (R3, R4; Read)

- STRINGS and IL resolve at load against the TESFile being read. The STRINGS LoadChunk 0x1401b30a0 reads the id from
  that file; id 0 gives QEmptyString (0x1401b3115); any other id is looked up under `BSFixedString(file+0x70)`
  (TESFile::GetFilename 0x140046b30) through PersistentStringInfo(name, ".STRINGS") and PSI::ResolveID 0x1401b32be. The
  IL ResolveID 0x1401b3920 uses the same key with StringFileInfo(name, ".ILSTRINGS"). Neither has a second lookup on a
  miss: there is no master fallback (R3).
- DL keeps the id (DL LoadChunk 0x1401b3370) and resolves it later: LoadDescriptionFromFile calls TESForm vtable slot
  24, GetDescriptionOwnerFile 0x14006ad00, which is GetFile(-1), the form's last file (0x140153680); WEAP 0x1403597b0
  and ARMO 0x140335590 redirect to another form at +0x2D8 and +0x2C0; GetText 0x1401b33f0 then calls the DL ResolveID
  keyed by that file (".DLSTRINGS"). A quest log entry asks GetQuestDataFile 0x1405d5760: a map lookup, else
  GetFile(-1) (R4).

## 4. Values (R5, R6, R7; Read)

- Id 0 is the empty string. An unknown id is ErrorStringC 0x1458d4ad8, built by 0x1429af2a0 from the literal
  `LOOKUP FAILED!` (0x142c5cf68), in PSI, SFI DL and SFI IL alike. In B the string is at 0x14247a630 and its users are
  the instructions at 0x14035495b, 0x140354997 and 0x1403519b4 (R5).
- STRINGS: the PSI constructor overwrites an existing key (0x1401b5be1), so the last entry wins. DL and IL:
  SFI::ResolveID 0x1401b7a91 and GetIndexForID 0x1401b70d0 binary-search the (id, offset) directory; an entry is a u32
  length and then the text, and a length of 1 or less takes the empty global (0x1401b7adf) (R6).
- The path: strrchr('.') cuts the stem, then `"%s/%s_%s%s"` builds `STRINGS/<stem>_en.<EXT>`; "en" comes from the
  global at 0x1436d4b40 (R7).

## 5. Measured over the retail plugins (M1 to M8)

- Fallout4.esm: 127,102 values (GMST excluded), STRINGS 41,468, DL 4,757, IL 74,953, id 0 5,924, 0 in no table. Only
  two ids sit in two tables: 00036CB7 and 00036CB9, MESG 0024A41E and 0024A41D FULL ("Weapon Paint Job - Enclave",
  "Armor Paint Job - Enclave"), whose DLSTRINGS copies are Japanese; the read rule picks STRINGS (M1, M2).
- The six DLCs (values / in no table): Robot 8,168 / 1, ws01 747 / 0, Coast 16,539 / 0, ws02 1,540 / 0, ws03 2,693 /
  0, Nuka 16,671 / 0. The one is DLCRobot INFO 01002C5B NAM1 id 00001F90 (NAM2 "Creature dialogue. Do not record VO"),
  in no table, Fallout4.esm's included (M1).
- SeventySix.esm: 310,843 values, 158,541 / 20,882 / 69,974, 61,434 id 0, 12 in no table. DESC of the 16 record types
  Fallout 4 lacks: 7,569 nonzero values, all DL (CSEN, KEYM, PPAK and UTIL DESC hold id 0 only). LSCR DESC 439, QUST
  NAM1 122 and DOOR CNAM 32 are STRINGS; BOOK CNAM 22 and QUST CNAM 2,841 are DL. The 12 are INFO BNAM, each equal to
  its own INFO's FormID and inside a response block (M3, M4).
- NW.esm: all 46,336 values resolve in nw_en; 44,034 are also in seventysix_en with the same text, 255 only in nw_en
  (M5).
- Skyrim.esm 73,955 values and Update.esm 1,050, 0 in no table; Skyrim FULL is 23,951 values, all STRINGS; both
  plugins carry flags 0x81 (M6).
- All 33 retail tables (11 plugins x 3) tile, are sorted and hold no duplicate id (M7, 33 and not 30).
- GMST string settings (an EDID starting 's'): Fallout 4 1,156 + 51 id 0, DLCRobot 9, Fallout 76 1,728 + 63, NW 1,
  Skyrim 920 + 9, Update 13 (M8; the 's' decider is Inferred).
- Every nonzero id that any table holds sits in the read rule's table, in all 11 plugins, GMST included (the design's
  check over the verifier's census, every (plugin, record, subrecord) row); 13 ids sit in no table (the DLCRobot NAM1
  and the 12 Fallout 76 INFO BNAM) and show `LOOKUP FAILED!`.

## 6. Near misses (the verifier's score table)

| near miss | values whose text changes | discriminates? |
| --- | --- | --- |
| kind by signature: DESC and CNAM DL, NAM1 IL, else STRINGS | Fallout4 359 (LSCR DESC 358, DOOR CNAM 1), SeventySix 593 (LSCR DESC 439, QUST NAM1 122, DOOR CNAM 32), NW 14, Skyrim 298, Update 3 | yes |
| kind by signature: DESC DL, NAM1 IL, else STRINGS | Fallout4 1,279, SeventySix 3,424, NW 244, Skyrim 1,102, Update 158 | yes |
| try every table, DL or IL first | Fallout4 2 (MESG FULL shows Japanese) | on Fallout4 only |
| try every table, STRINGS first | 0 everywhere | no |
| the master's tables for an override record | DLCRobot 51, ws01 5, Coast 2, ws03 1, Nuka 8, NW 255, Update 4 (DLCRobot KYWD 00047E2C: own "Top Slot", master "Yellow 1") | yes (ws02 changes 0) |
| own tables, then a master fallback | 0 everywhere | no; the engine does not do it (R3) |
| big-endian ids | almost every value | yes |

## 7. Stated approximations and Open items

- Fallout 76 kinds: Fallout 4's classes, with DESC as DL for the 16 types Fallout 4 lacks. Inferred (its exe is
  encrypted, and no runtime dump is made); Measured to agree on every id a table holds. CSEN, KEYM, PPAK and UTIL DESC
  hold only id 0, so their kind is untested.
- Skyrim kinds: the same rule. Inferred (TESV.exe's load paths were not read); Measured to agree. APPA DESC holds only
  id 0.
- TERM DESC as STRINGS: Inferred from one investigator tag (BGSTerminal::Load 0x140307c22, a STRINGS LoadChunk call);
  no generated schema gives TERM a DESC field, so no retail value tests it.
- ALCH, SPEL, SCRL and COBJ DESC, TERM DESC, WNAM, BTXT, ITXT and UNAM, NPC_ SHRT and RACE TTGP: the verifier's
  analyzer did not tag these sites; their kinds rest on the callee (LoadDescriptionData is DL, the STRINGS LoadChunk
  is STRINGS) and on the data.
- The Steam exe: Read for MESG DESC, BOOK DESC and CNAM, QUST CNAM, INFO NAM1, LSCR DESC, DOOR CNAM and TESForm slot
  24; the other sites are Inferred for it (R9 PARTIAL).
- Ownership in a load order: BMT shows the winner's record whole and resolves its ids against the winner's tables,
  which is the engine's rule for STRINGS and IL, and for DL whenever the winner carries its own DESC or CNAM. Outside a
  load order BMT has no last file and uses the record's own plugin (the engine's GetFile(-1) would use the form's last
  file).
- WEAP and ARMO descriptions: the engine resolves through another form's last file when the pointer at +0x2D8 / +0x2C0
  is set (identity of that form Inferred); BMT uses the record's own plugin. 0 of the 63 DLC WEAP and ARMO records with
  a nonzero DESC carry a template, so no retail value moves.
- Duplicate ids: BMT's dictionaries keep the last entry for all three tables, where the engine binary-searches DL and
  IL; no retail table holds a duplicate.
- Language: BMT tries "English" and then "en"; the engine reads the global at 0x1436d4b40 ("en"), whose INI source was
  not traced. Other languages are unmeasured.
- Where the tables are found: loose `Data\Strings`, then the BSAs, then the BA2s by name (BMT's order); the engine's
  archive precedence was not read. On retail each table exists once.
- Text decoding: an entry whose bytes are UTF-8 is read as UTF-8, every other one as Windows-1252 (2026-12-16;
  before that every entry was Windows-1252, so Fallout 76 showed "GrÃ¼zi" for "Grüzi"). Measured over every
  string: Fallout 76's 78 tables hold 2,208,196 strings beyond ASCII, all UTF-8; Fallout 4's translations are
  UTF-8 and its English tables Windows-1252 (75 strings, and 2 Japanese ones in UTF-8; Automatron 3, Nuka-World 2);
  Starfield's translations are UTF-8 and its English tables Windows-1252 (228). No Windows-1252 string is valid
  UTF-8 by chance. The engine's code page was not read.
- Open: an override that drops DESC or CNAM (whether Load resets the id first); the debug flag at 0x1436d95f8 that
  prefixes DL/IL text with `<ID=%08X>` (default not traced; BMT assumes off); that QDelocalized (TESFile+0x334 bit 7,
  Read in A 0x1401320f0 and B 0x1402f9380) mirrors TES4 0x80 (its writer was not traced); Fallout76.exe's and
  TESV.exe's load paths; GMST string settings in Skyrim (Fallout 4 and Fallout 76 resolve them since `e880cbfc8`,
  through xEdit's `wbGMSTUnionDecider`, which no executable read confirms; reference/fallout4-fallout76.md); the
  45 LoadFullNameChunk sites and the untagged sites, Read per site only by a register trace; Starfield (no LString
  field in its schema yet, kinds unread).
- Closed (O-9, package QUEST-LOG-NESTED, section 9): lstrings under an unsigned array nested inside a group stayed raw
  in BMT's decoder (DecodeOneGroup walked only a group's signed children): QUST CNAM (Fallout 4, Fallout 76, Skyrim),
  INNR WNAM (Fallout 4, Fallout 76) and Fallout 76 QUST PEWR. The decoder now walks them in those three games.

## 8. BMT

- `LStringFieldKinds.For(game, record, subrecord)` is the rule of section 2 for Skyrim, Fallout 4 and Fallout 76, null
  for every other game: INFO NAM1 IL; DESC STRINGS in LSCR and TERM, DL elsewhere; BOOK and QUST CNAM DL; else
  STRINGS. `NotFoundDisplay` gives `LOOKUP FAILED! (.<EXT> 0x<ID8>)`: the engine's literal with BMT's annotation of
  the table and id.
- `SchemaRecordDecoder.Decode(..., localizedStrings)`: with the plugin's tables and a rule, an lstring field's `Value`
  is the text ("" for id 0, the not-found display for a miss), `RawValue` the u32 id in the plugin's byte order
  (`LocalizedStringTables.ReadStringId`, big-endian on the Xbox 360 Skyrim master) and `DecodedNode.StringTable` the
  table; a subrecord too short for an id names no table. Without tables (a non-localized plugin, missing tables,
  Morrowind, RecordEdgeExtractor) or for a game with no rule, the field keeps `<lstring #N>`.
- The three decoder callers (the eager parse, the lazy `DecodedTreeSource`, the Fallout 3 and New Vegas enricher) pass
  their parser context's tables, so each record resolves against its own plugin's tables; a load order shows the
  winner's record whole.
- `LocalizedStringTables` reads a DL or IL entry whose length word is 0 or 1 as "" (R6); no retail entry has length 0,
  and every retail length-1 entry is a NUL, so no retail value moves.
- Unchanged: the typed path (`RecordParserContext.ReadLString` returns "" on a miss, so display names fall back to
  the EditorID where the engine shows `LOOKUP FAILED!`), the presentation profiles (they read `RawValue`; QuestProfile's
  log entry rows, section 9, show `Value`), GMST DATA (raw; Fallout 4 and Fallout 76 decoded since `e880cbfc8`, Skyrim
  since SK-VIEWS-2), non-localized plugins and Morrowind BOOK TEXT (placeholders).
- Tests: `LStringFieldKindsTests` (every generated signed lstring pair against the census's golden map, with the kind
  by signature as the near miss), `SchemaRecordDecoderLocalizedStringTests` (synthetic tables over the real generated
  layouts), `DecodedTreeSourceLocalizedStringTests` (the lazy source, the schema parser and the enricher each hand
  the decoder the plugin's tables, with the same context without tables as the near miss),
  `LocalizedStringTablesTests.ParseTable_LengthZeroAndOneEntries_AreEmpty`, and Bucket B
  `LocalizedNestedStringRetailTests` (Fallout4.esm's MESG, LSCR, DOOR, BOOK, QUST and INNR, DLCRobot.esm, NW.esm,
  Update.esm, and Skyrim.esm's and its Xbox 360 master's QUST: per-table counts, a SHA-256 of the walked values, the
  raw lstring-pair node count, 0 since O-9 closed, exact texts and the controls, each pin skipped on another plugin or
  table file; the kind-by-signature control discriminates on every pin but the two Skyrim.esm quest pins, where it
  changes 0 texts) and `LocalizedBaseNameResolutionTests.DecodedTreeFull_EqualsTheRecordsDisplayName`.

## 9. Nested groups (QUEST-LOG-NESTED, 2026-11-30)

The generated schemas nest a quest's log entries in an unsigned array inside each stage group (Stages > Stage {INDX,
Log Entries [ Log Entry {QSDT, Conditions [CTDA, CIS1, CIS2], CNAM, NAM0, ...} ]}), a naming rule's names inside its
ruleset (INNR Naming Rules > Ruleset {VNAM, Names [ Name {WNAM, Keywords {KSIZ, KWDA}, XNAM, YNAM} ]}) and a Fallout 76
public event's rewards inside its data (QUST Public Event Data {PEDF, ..., Possible Rewards [ {PEWI, PEWR} ]}). BMT's
non-Starfield walk consumed only a group's signed children, so each stage ended at its INDX and the rest fell to the
record's walk: top-level raw nodes (QSDT, CNAM, the stage and target conditions) or, where a top-level member declares
the same signature, a wrong binding (Skyrim AVIF's perk tree connections CNAM read as the record's Skill Category;
Skyrim QUST objective targets bound to the record's top-level Targets; Fallout 76 leveled list entry conditions bound to
the record's Conditions; Fallout 76 RACE head data markers read as skeletal data markers).

- The rule (Skyrim, Fallout 4 and Fallout 76 only; `DecodeContext.WalksNestedGroups`): inside a group, an unsigned
  ArrayDef or StructDef child whose entry signatures hold the next subrecord's is decoded in place (an array by
  DecodeArray, a struct as one more group), and kept only when it consumed a subrecord. An unsigned union child is
  left as before. Oblivion, Fallout 3 and New Vegas keep the signed-children walk: their record views read the
  fragmented quest tree (QuestProfile's flat stage read, OblivionTopicQuestPackageFields), and the change was not
  measured on them.
- Measured by an emulation of both walks over the generated schemas (tools/walk.py and moves.py in the package
  folder TestOutput/matrix-plan-20261116/QUEST-LOG-NESTED; measure/moves-*.txt). Moved subrecords, every one into the
  nested member that declares it: Skyrim.esm (original, Special Edition and Xbox 360 alike) 9,655 in QUST (9,453),
  AVIF (195) and MESG (7); Update.esm 1,694; Fallout4.esm 32,536 in QUST, ARMA (bone scale modifiers), INNR, TERM, NOCM
  and MESG; DLCRobot.esm 2,897; SeventySix.esm 105,771 in 15 types (QUST, LVLI, LVLN, ENTM, INNR, TERM, ARMA, NOCM,
  RACE, REGN, SNDR, CHAL, MESG, COEN, NPC_); NW.esm 46,994. In every plugin the subrecords left without a node are the
  same before and after (a top-level member that consumes nothing: Skyrim.esm 195,268, 57,017 of them QUST alias
  subrecords such as ALST, ALID and ALED: the aliases are an array of a union of unsigned structs, which neither walk
  decodes; measure/dropped-skyrim-qust.txt).
- The lstrings it reaches resolve by section 2's rule: QUST CNAM .DLSTRINGS (Skyrim.esm 771 of 771, Update.esm 155,
  Fallout4.esm 921, DLCRobot.esm 46, SeventySix.esm 2,841, NW.esm 230; none id 0, none in no table), INNR WNAM
  .STRINGS (Fallout4.esm 808 and 26 id 0; SeventySix.esm 1,605 and 38 id 0) and Fallout 76 QUST PEWR .STRINGS
  (SeventySix.esm 161, NW.esm 5). The Xbox 360 Skyrim master stores its 771 log entry ids big-endian (771 resolve so,
  0 read little-endian) and its Skyrim - Interface.bsa holds tables byte-identical to the PC's loose ones. Read from
  .STRINGS instead, every log entry text changes (the control of LocalizedNestedStringRetailTests). Over every type
  of Skyrim.esm but GMST the decoder now reaches 73,955 values (M6's total; 66,088 nonzero, 7,867 id 0), every one in
  its rule's table, where it reached 73,184 before.
- QuestProfile (Skyrim's default branch and the Fallout 4 / Fallout 76 branch) reads a stage's "Log Entries": the
  stage row "[index]" keeps its flags (the last log entry's QSDT; on a stage whose log entries store different flags,
  each in stored order: Skyrim.esm 9 stages, Fallout4.esm 54) and a row per log entry with text follows ("[index] Log
  Entry", or "[index] Log Entry n" when the stage has several). Skyrim.esm 771 such rows on 5,220 stages, Fallout4.esm
  921 on 8,680, NW.esm 230 on 875. The Papyrus fragment annotation still finds the stage rows. New Vegas and Fallout 3
  keep the flat read (last flags, no text row). The log entry rows count toward the eight rows up to which a list
  starts expanded (RecordDetailHelpers.ListSection), so 42 Skyrim.esm, 27 Fallout4.esm and 4 NW.esm Stages lists that
  opened expanded now start collapsed (tools/expand.py, measure/expand.txt; MQ103's among them).
- Tests: `SchemaNestedGroupWalkTests` (CWObj's and AVEnchanting's retail bytes, a naming rule and an event reward, each
  with the signed-children walk as its near miss, and New Vegas's flat tree), `SchemaRecordDecoderLocalizedStringTests`
  (the nested CNAM, WNAM and PEWR, the Xbox 360 byte order), `QuestLogEntriesTests` (the window's Stages rows, both byte
  orders, Fallout 4 and Fallout 76, id 0 and a missing id, New Vegas unchanged), `Fallout4ProfileSyntheticTests`
  (the new tree shape), and Bucket B `LocalizedNestedStringRetailTests` and `QuestLogEntriesRetailTests` (every
  quest's Stages rows on Skyrim.esm, its Xbox 360 master, Fallout4.esm and NW.esm; each pin names its plugin and its
  string tables by SHA-256 and skips on another file, the tables through the shared `StringTableIdentity`; HEAD's
  digest, derived from the pinned rows, is a consistency check, and the near miss that discriminates is the default
  suite's walk with New Vegas's rule).
