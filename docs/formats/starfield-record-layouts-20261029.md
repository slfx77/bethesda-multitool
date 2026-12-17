# Starfield record layouts from xEdit SF1 (SF-SCHEMA)

Status: landed with the SF-SCHEMA package (commit `575b80b96`). Layouts are xEdit's `wbDefinitionsSF1.pas` at checkout
e0e529a2 (with `wbDefinitionsCommon.pas` and `wbInterface.pas`), a FORMAT ORACLE: every field name, enum and flag in
sections 1 to 8 is xEdit's. Nothing was read in Starfield.exe for them; Starfield.exe was read only for the eight
undeclared keys of section 9 (SF-KEYS8, a later lane). Evidence: `TestOutput/re-wave-20261029-newgen/SF-SCHEMA/` (re/
the investigator, verify/VERDICT.md the independent verifier, design/ the design and its measurements). Only the
verifier's CONFIRMED claims are facts here; its corrections replace the investigator's figures, and the ablation numbers
(C16) are not quoted.

Labels: Read, Measured, Ported (the C# generator re-implemented in Python and run), Inferred, Assumed, Open.

## 1. What changed

- `tools/EsmSchemaGen` reads the SF1 constructs (forms P1 to P10) and emits `StarfieldSchema.g.cs` with
  `emit wbDefinitionsSF1.pas ... StarfieldSchema`. Rule P11: every form is gated on the game being SF1, so the seven
  committed schemas lower exactly as before (GeneratorIdentityRealFileTests compares each against HEAD's generator
  output, recorded before the change). `emit-all` is never run for this change: it would rewrite the committed schemas,
  which predate the HEAD generator (C1).
- The records view decodes the Starfield types in `StarfieldSchemaGate` (115 at design time, 121 since SF-VMAD-WALK; the
  final count is the constant's) through Starfield-only decoder rules R-D1 to R-D8; every other Starfield type lists by
  EditorID and name.
- Starfield is schema-primary (owner call 7.1): its typed GMSTs and its typed dialogue ride the bridge.
- Starfield localized strings take Fallout 4's loader classes (R-D7).

## 2. Facts (CONFIRMED by the verifier)

| id | fact | control (near miss) |
|---|---|---|
| C2 | HEAD's generator on SF1: 186 records, 16 lost, 6 parse failures (NPC_ "Int64", BMOD "Pointer", PNDT "E24", STBH "[", GPOF, GPOG), REFR, ACHR and the placed-projectile records unseen, 3,987 raw members (Ported, Read) | the port reproduces the committed raw counts |
| C3 | `LastList` takes a trailing index list or `[]` as the member list: 46 / 39 / 47 empty structs in the committed FO76 / FO4 / Skyrim schemas | code read |
| C4 | `itu8` lowers to U32 at HEAD: GRAS DNAM stored 38 on 189 of 189, LCTN DATA stored 8 on 6,017 of 6,017 | case-sensitive reading: 41 and 14 bytes, 0 matches |
| C5 | with the forms: 202 records, 0 disagreeing instances on all 14 masters; 8 undeclared keys (8,529 instances in Starfield.esm alone: ARMA FLLD 6,636, PERK PRUC 1,231, ARMA XFLG 374, ARMO XFLG 65, ARMO QUPA 134, WEAP QUPA 51, KYWD WAIM 19, WFIR 19; 9,470 over the 14 masters, section 9) | committed FO76 schema: 106 keys / 292,599 instances; FO4: 90 keys / 364,093 |
| C6 | per-key discriminators: STAT OBND 24 vs FO76 12; NPC_ ACBS 16 vs 20; AIDT 7 vs 24; OPDS 80 vs 44; ALCH ENIT 56 vs 33; BOOK DNAM 17 vs 13; QUST QSTA 12 vs 14; SPEL SPIT 27 vs 36; HAZD DNAM 92 vs 52; LVLP LVLO 12 vs 4 | 87 keys at 0 percent plus 8 partial (88 plus 8 with INFO ENAM) |
| C7 | NPC_ FMRS 4 B on 153,046, FMSI 82,548, BMPV 74,673; BIOM GNAM 84 B on 49,855; PNDT ENAM 72 B on 1,765 | absences in FO76/FO4, not refutations |
| C8 | gate: 115 types exact in every record of every master (114 at the 64 KiB cap plus SFTR uncapped); 7,490,102 records walked | STDT 3 of 124 (PCCC); exact consumption refutes a layout, proves no value |
| C9 | component blocks: 178,328 BFCB in 126,317 records of 65 types (Starfield.esm), every block closed by a 0-byte BFCE, depth 1; the variant is the first member that accepts the next signature (wbInterface.pas:12707-12722, :12256-12264); DATA/DAT2 arms by the component name (SF1.pas:1738-1810) | opaque blocks lose 383,614 inner subrecords; VLMS and STRD do not consume (blockers) |
| C10 | HEAD decodes a signed array one element per subrecord; 218,200 of 924,823 signed-array subrecords in Starfield.esm hold more than one | per-key element counts below |
| C11 | HEAD maps each signature to its first top-level member and skips unsigned group children; 21 position-ambiguous keys in Starfield.esm | consequence Inferred (no run) |
| C12 | GMST: `s` 995 of 1,009 in starfield_en.strings (14 zero); `f` 1,166 of 1,167 plausible, 0 resolve as ids; `b` 6 of 6 in {0, 1}; `i` 94; `u` 36; every DATA 4 B | `f` read as ids: 0 of 1,167 |
| C13 | INFO NAM1 130,276 of 130,284 in .ilstrings; NPC_ FULL 2,603 and LCTN FULL 5,863 in .strings; BOOK DESC 942 of 992 in .dlstrings | 0 ids in the other two tables |
| C14 | wbDouble is mapped; PNDT ENAM 72 B = 6 doubles + 4 floats + 2 B + 6 unused | code read |
| C15 | xEdit's IsFO4Plus includes Starfield; CommonHelpers' model is not SF1's | LVLO 12 B either way |
| C17 | Starfield.esm: 3,829,247 records with TES4, 181 signatures, 21,306,534 subrecord instances; 14 masters 7,490,102 records | none |

Designer measurements (from the verifier's caches): DIAL TIFL 68,154 subrecords holding 126,347 FormIDs, 4,694 empty
(D1); LCTN KWDA 5,772 subrecords, 9,416 FormIDs (D2); COBJ FVPA 1,993 subrecords, 5,384 elements of 12 B (D3); LENS DNAM
328 subrecords, 23 of 4 B (D4); 1,690 component blocks in gated types in Starfield.esm, 2,109 over the 14 masters (D5);
129,965 gated records in Starfield.esm, 165,273 over the 14 (D6); KEYM 6, LVLB 1, PGRE 53 VMAD subrecords in gated types
(D7); form version 581 on 3,829,234 records (D9).

## 3. Generator forms (tools/EsmSchemaGen; Starfield only, P11)

- P1: the extended lexer reads `digits [. digits] (e|E) [+|-] digits` as one Float token.
- P2: an inline `function(...) begin ... end` or `procedure(...)` argument is an opaque callback; a union whose decider
  is one is named `<callback>`.
- P3: `a + b` folds numbers and strings and otherwise is a set expression; named signature arrays
  (`sigBaseObjects : TwbSignatures = [...]`) resolve as FormID target lists.
- P4: function templates whose result type is an `Iwb...Def` interface, top level or inline (`var X [: T] :=
  function ...`, a line break allowed after `:=`). A body runs in order: assignments to `Result`, to the function's
  name and to locals; `Result.Modifier(...)`; `if ... then ... else` by the condition evaluator (an undecidable
  condition takes the THEN branch, stated). Overloads by argument count, then by whether argument 0 is a signature.
  Precedence: builders, the game file's templates, `CommonHelpers`, Common's templates, symbols. Deciders and callbacks
  (any other result type) keep their names.
- P5: `wbRefRecord` like `wbRecord`; procedure templates, top level or inline (`var ReferenceRecord := procedure(...)`,
  SF1.pas:7935), instantiated by their call statements (8 records, SF1.pas:7998-8005).
- P6: `IsSF1`, `IsFO4Plus`, `IsFO76SF1` take their first argument and every other `IsX` its second; `IfThen` takes the
  arm its condition selects over `wbIsStarfield` (true), the other `wbIsX` (false), `wbGameMode` (gmSF1, the last
  TwbGameMode value), `wbSimpleRecords` and `wbRemoveOffsetData` (false, Assumed: SA-5). The game is set before Common
  is parsed.
- P7: the member list is the last list holding a call, an identifier or nil; numbers-only and empty lists are index
  lists. A nil member is dropped (an `aOptionalFromElement` after it is lowered to match).
- P8: `wbLenString` (FieldDef LenString, prefix 1/2/4, default 4), `wbGUID` (16 bytes), `wbMarker(Req)` (EmptyDef),
  signed `wbUnused`, `wbSubRecord`, `wbStructExSK`, `wbRStructs(SK)` (greedy array of a struct), `wbStructs` (array of a
  struct, count 0), `wbHalf`, `wbIsNotFlag` and `wbFromSize` (their inner member), `wbRecursive` (opaque, not tallied:
  only VMAD uses it).
- P9: bare builder names (`wbFloat`, `wbHalf`, `wbUnknown`, ...) take their defaults.
- P10: it-types match the closed list `itU8` to `itS64` ignoring case, never a prefix (ITMC, ITXT and ITID keep their
  signatures); `aOptionalFromElement` is kept (one position later after `wbStructSK`'s numbers-only `aElementMap`); a
  count-less `wbArray` is Count 0; `arcU32/16/8` are -1/-2/-4; `.SetCountPath(name)` sets `CountRef` (a string, a
  `csX` string constant or a signature); `.SetCountPathOnValue` is not a count path (DIAL TIFL, SF1.pas:8738).
- P11: every form above tests `IrBuilder.Game == "SF1"`; every other game takes HEAD's lexer, walker and lowering.

Generation (the integrator; never `emit-all`):

```
dotnet run --no-build --project tools/EsmSchemaGen -c Release -- Sample/Reference_Code/TES5Edit/Core/wbDefinitionsSF1.pas
dotnet run --no-build --project tools/EsmSchemaGen -c Release -- emit Sample/Reference_Code/TES5Edit/Core/wbDefinitionsSF1.pas src/BethesdaMultitool/Core/Formats/Esm/RecordModel/Generated/StarfieldSchema.g.cs StarfieldSchema
```

The first prints the coverage line (expected `parsed 202 record(s), 0 failure(s)`, which Sf1DefinitionsRealFileTests
asserts; Inferred until a run is recorded) and the unmapped builders; the integrator records both here and in the commit
message.

## 4. Decoder rules (SchemaRecordDecoder; entered only when the game is Starfield)

- R-D1: a signed array (an ArrayDef with a signature) is ONE subrecord holding all its elements (R-D2 counts). It does
  not repeat at the cursor: a second subrecord of its signature right after it reaches the record-level fallback and is
  counted OutOfOrder. Only a greedy array (no signature of its own) repeats.
- R-D2: inline arrays: Count > 0 that many; 0 to the end of the data; -1/-2/-4 a little-endian u32/u16/u8 count prefix;
  a `CountRef` naming a sibling decoded earlier in the same struct gives the count, else an integer of that name decoded
  earlier in the same subrecord (an enclosing struct's; the verifier's consumer resolves count paths the same way); a
  signature such as KSIZ, or a path with a backslash, is not resolved: Count 0 applies (SA-4, O-12); other negative
  counts (varint, terminator) are one opaque node.
- R-D3: LenString: a 1, 2 or 4-byte little-endian length, then that many bytes, shown as ASCII with trailing NULs
  trimmed (SA-8).
- R-D4: a group whose first member is BFCB is a component block: the BFCB string names the component until the block
  ends; an unsigned union takes the FIRST variant that accepts the next subrecord; `wbBFCDATADecider` arms 1 Star, 2
  Orbited, 3 Orbital, 4 UniqueOverlayList, 5 UniquePatternPlacementInfo, 6 OverlayDesignatedPlacementInfo, else 0;
  `wbBFCDAT2Decider` 1 BlockHeightAdjustment, 2 SurfaceTreePatternSwapInfo, 3 BlockEditorMetaData, else 0 (ordinal,
  exact name compare; the arm index is the 0-based position, which C9's hand decode confirms).
- R-D5: members match in record order with a cursor: a subrecord goes to the first member at or after the cursor that
  accepts it (a signed member its signature; an array its element's; a struct its signed children and, through unsigned
  arrays and structs, theirs, never through an unsigned union, except a leading union of signature markers, which alone
  opens its struct (SECH Echo, `575b80b96`); a union its variants'). At record level a subrecord no member after the
  cursor accepts falls back to the first member anywhere that accepts it (SA-3) and is counted
  OutOfOrder; inside a group it ends the group (GroupEnded is counted when a member after the group's first would have
  taken it before the cursor). Its control is Inferred: Fact 1 prints the order counts and an estimate of the bindings
  that differ from HEAD's map.
- R-D6: GMST DATA (`wbGMSTUnionDecider`) by the EDID's first character, case-sensitive: `s` LString, `i` S32, `f`
  Float, `b` U32 with the bool enum, `u` U32; no EDID, an empty one or another character: S32.
- R-D7: localized strings: Fallout 4's loader classes (INFO NAM1 .ILSTRINGS; DESC .DLSTRINGS but LSCR and TERM; BOOK and
  QUST CNAM .DLSTRINGS; else .STRINGS). Measured basis in gated types: LCTN FULL (C13) and GMST `s` DATA (C12).
- R-D8: an optional `SchemaDecodeDiagnostics` counts Unmatched, OutOfOrder, Leftover, Truncated, Opaque and GroupEnded
  per (record type, path); it never changes the tree and is filled for Starfield only. Also Starfield-only: an unsized
  zstring stops after its first NUL; a byte array takes its fixed width, the rest for width 0, a -1/-2/-4 length prefix,
  nothing for -255; `wbUnused` the same; a struct ending before a member it requires (below `OptionalFromElement`, or
  any) that cannot be empty is Truncated.
- R-D9: every branch tests the game; every other game decodes as before, byte for byte.

## 5. Gate and loader

- R-G1: `StarfieldSchemaGate.Types` (internal): AACT, AAMD, AAPD, AFFE, AMBS, AMDL, AMMO, AOPF, AOPS, AORU, AVIF, AVMD,
  BIOM, BMOD, BNDS, BPTD, CAMS, CHAL, CLAS, CLFM, CLMT, CNDF, COBJ, COLL, CPTH, CSTY, DEBR, DFOB, DIAL, DLBR, DMGT,
  DOBJ, EQUP, FACT, FLST, FSTP, FXPD, GBFT, GCVR, GLOB, GMST, GPOF, GPOG, GRAS, HDPT, IDLE, IDLM, INFO, INNR, IPDS,
  IRES, KEYM, KSSM, LAYR, LCRT, LCTN, LENS, LGTM, LSCR, LTEX, LVLB, LVLI, LVLN, LVLP, LVSC, MAAM, MATT, MESG, MOVT,
  MRPH, MUSC, MUST, NAVI, NOCM, NPC_, OMOD, OSWP, OTFT, OVIS, PACK, PCBN, PCCN, PCMT, PGRE, PHZD, PMFT, PTST, RACE,
  REGN, REVB, RSGD, RSPJ, SCCO, SCOL, SDLT, SECH, SFBK, SFPC, SFPT, SFTR, SMBN, SMEN, SMQN, SOUN, SPCH, SPEL, SPGD,
  STAG, STBH, STMP, STND, TMLM, TRAV, TRNS, TXST, VTYP, WATR, WBAR, WKMF, WWED, ZOOM. `EsmSchemas` serves only these for
  Starfield. PGRE and PHZD are gated but are placement children the schema parser does not list.
- Admitted by SF-VMAD-WALK (2026-12-17): INFO, NPC_, LVLI, LVLN, PACK, TMLM, held at design time for VMAD only (O-1).
  The Starfield walk reads a VMAD with VmadReader, and Fact 1 then finds no issue in any record of the six.
- Held, with blockers: WTHR (PNAM from a sibling path) and PERS (DAT2 over the verifier's cap; O-2); STDT and PNDT
  (HoudiniData PCCC); KYWD (19 records carry BGSAdaptiveTriggerData_Component), ARMA, ARMO, WEAP, PERK (the 8 undeclared
  keys: read from Starfield.exe, see section 9; not declared in BMT yet; owner call 7.5); the blob families REFL, NVNM,
  RDIF, PCCC, PTCL, XNSE, WRLD CLSZ/OFST, LGDI, and the component keys VLMS and STRD (O-3).
- R-G2: a type stays gated only while Fact 1 finds no Unmatched, Leftover or Truncated issue in any record of it in any
  present master. A type that fails is removed with its reason recorded here (owner call 7.4: small types removed;
  DIAL, GMST, LCTN, COBJ or BIOM failing returns the package to its author).
  Removed at integration: none; the committed gate (`575b80b96`) holds the 115 types above.
- R-G3: Starfield is schema-primary like FO4 and FO76. The bridge keeps the typed GMSTs (the 3D view reads them) and the
  typed dialogue (quests, topics, lines, tree), because `DialogueExtractors.For(Starfield)` throws; the schema parser
  does not call the extractor for Starfield. Every listed Starfield record is now a GenericEsmRecord beside its bridged
  typed record, so `TotalRecordsParsed` counts bridged records twice, as for FO4 and FO76.
  On the world map the categories from typed lists outside the bridge now come only from the generic records: placed
  NPC_ actors lose the Npc category, and AMMO, KEYM, NOTE, OMOD, SOUN, TERM and leveled lists lose theirs. Bounds do not change
  (the typed handlers read only a 12-byte OBND, so the 24-byte Starfield OBND gave none before; O-7), and SF1 defines
  no PWAT record.

## 6. Bucket-B pins (StarfieldSchemaParseIntegrationTests; RUN_BUCKET_B=1)

Fact 1 streams every gated record of Starfield.esm and the 13 other masters present beside it (no master is mapped):
admission (R-G2) for every type; records per type (D6: 129,965 in Starfield.esm and 165,273 over the 14 for the 115
types, 273,490 and 348,141 for the 121, recomputed from the final gate); component blocks (1,690, and 2,109 over the 14
for the 115; 1,919 and 2,446 for the 121); GMST arms (`s`
1,009, `f` 1,167, `i` 94, `u` 36, `b` 6; `s` resolved 995, zero 14); LCTN (6,017 DATA with Min/Max Level, FULL resolved
5,863, KWDA 9,416 items over 5,772, near miss 5,772); DIAL TIFL (126,347 items over 68,154, 4,694 empty; near miss
68,154); COBJ FVPA (5,384 over 1,993); GRAS DNAM 38 B x 189 (near miss 41); BIOM GNAM 84 B x 49,855; LENS DNAM 328, 23
of 4 B (the binding printed, O-11); no localized id found only in another table. Printed: per-type issue counts, the
count and length-prefix keys with their near miss, and the R-D5 binding estimate. Fact 1b
(StarfieldSchemaUngatedDecodeReportTests, Tool) reports the ungated types over Starfield.esm; Fact 2 loads SFBGS004.esm
(52 GMST with trees) and FAILS when that DLC master, loaded alone, is not detected as Starfield (the detection is
Assumed: a failure there is a detection question, not a layout one); Fact 4 (StarfieldSchemaOpenBenchmarkTests, Benchmark) times a full Starfield.esm open.

## 7. Stated approximations

- SA-1: names, enums and flags are xEdit's. SA-2: Starfield records reach no new profile (DIAL's New Vegas profile reads
  what it finds); since SF-VMAD-WALK RecordProfiles.Get(type, game) holds it, so NPC_ and PACK, now decoded, show their
  decoded fields. SA-3: the record-level out-of-order fallback is HEAD's map, counted. SA-4: signature count paths
  (KSIZ) are not enforced. SA-5: `wbSimpleRecords` and `wbRemoveOffsetData` are false. SA-6: VMAD stayed opaque at
  design time; since SF-VMAD-WALK VmadReader reads it. SA-7: the 8 undeclared keys stay raw (read from Starfield.exe in
  section 9; BMT does not decode them yet). SA-8: GUIDs show as 16 bytes; length-prefixed strings as ASCII. SA-9: the
  decoder rules are Starfield-only, so Fallout 4, Fallout 76 and Skyrim keep their single-element arrays, and Skyrim its
  raw GMST DATA (owner call 7.2, which now covers Skyrim only: Fallout 4 and Fallout 76 decode GMST DATA by xEdit's
  wbGMSTUnionDecider since `e880cbfc8`, SchemaRecordDecoder.TrySelectGameSettingVariant). SA-10: Starfield dialogue is
  the typed New Vegas-shaped parse. SA-11 (package): an unsigned union with a named decider BMT does not implement
  (SCEN's wbRUnion deciders) is resolved by signature like wbRUnion; a template `if` whose condition cannot be decided
  takes its THEN branch; an inline union whose decider BMT does not implement but whose arms share one width reads its
  first arm (HEAD's representative read) and is counted Opaque.

## 8. Open

O-1 VMAD reader (closed: VmadReader, `de98f8e60`; the Starfield walk uses it since SF-VMAD-WALK). O-2 WTHR PNAM and PERS
DAT2. O-3 procedural blobs and VLMS/STRD. O-4 the 8 undeclared keys: read from Starfield.exe in section 9 (shape,
loaders, use); what stays open of them is O-13 to O-17, and BMT does not declare them yet. O-5 position-ambiguous keys
outside the gate. O-6 localized kinds beyond the measured keys (ARMO FULL's 85 ids in no English table). O-7 24-byte
OBND into `GenericEsmRecord.Bounds` (owner call 7.6). O-8 varint and terminator arrays. O-9 the build cost of the
generated file. O-10 the investigator's unverified counts stay unused. O-11 the order of LENS DNAM. O-12 count paths
with a path separator.

## 9. The eight undeclared keys, read in Starfield.exe (SF-KEYS8)

Read statically in the shipped Starfield.exe (102,476,200 bytes, SHA-256 7e9adb14...a60f9d28) with pefile and capstone,
and counted over the 14 masters. Evidence: `TestOutput/re-wave-20261029-newgen/SF-KEYS8/` (re/ the investigator,
verify/VERDICT.md the independent verifier, with its own ESM walker and its own executable reader: RTTI, a recursive
flow walk, a symbolic dispatch census that follows sub-chains, RIP cross-references). The verifier confirmed every count
and the conclusion for every key; its returned rows mark PERK PRUC, the two QUPA rows and the census of other keys
PARTIAL, and its corrections (listed below) replace the investigator's figures. Addresses are Starfield.exe virtual
addresses. Class names come from RTTI; setting, binding, event and default-object names come from strings. The proposed
names are the verifier's final table, not xEdit's: xEdit declares none of the eight for these records.

Counts (Measured; two walkers, the investigator's and the verifier's, agree on every figure): 9,470 instances over the
14 masters; C5's 8,529 is Starfield.esm alone. Records walked, overrides included: ARMA 1,238, ARMO 1,168, PERK 608,
WEAP 452, KYWD 6,965. The count column gives the 14 masters, then Starfield.esm in parentheses.

| id | record | key | proposed name | stored type and shape | count, 14 masters (Starfield.esm) | what the game does (loader; user) | label |
|---|---|---|---|---|---|---|---|
| C18 | ARMA | FLLD | Light Layer (model slot MOD2..MOD7), not read by the game | u32, exactly 6 per record outside any BFCB, the k-th closing the k-th slot of MOD2, MOD3, MOD4, MOD5, MOD6, MOD7 (written even when the slot has no model); always 01000000 | 7,428 = 6 x 1,238 (6,636); SFBGS003 54, SFBGS00D 36, SFBGS050 456, ShatteredSpace 246 | skipped: TESObjectARMA load 0x140A77370 has no case; the unmatched path 0x140A793AE moves to the next chunk unread; each model at ARMA+0x90 keeps its constructor's light layer 1 (0x140444CF9) | Read (skip); Measured; PARTLY settled (bit names Inferred, xEdit's) |
| C19 | ARMA | XFLG | Model Flags, editor copy of the following MOnF, not read by the game | u8, immediately before MO2F, MO3F, MO4F or MO5F and equal to it; 0x02 x261, 0x01 x114, 0x03 x5 | 380 in 178 records (374) | skipped by 0x140A77370 (same path); the game reads the MOnF byte instead: MO2F compared at 0x140A78260, its handler 0x140A7838D reads 1 byte into ARMA+0xAD = model[0]+0x1D | Read; Measured 380 of 380 equal; PARTLY settled (bit names Inferred) |
| C20 | ARMO | XFLG | Model Flags, editor copy of MO2F or MO4F, not read by the game | u8, always 0x02, immediately before MO2F (70) or MO4F (1) and equal to it | 71 in 70 records (65) | skipped: TESObjectARMO load 0x140A7C5D0 has no case (58 dispatched signatures); the unmatched path 0x140A7C940 moves to the next chunk | Read; Measured 71 of 71 equal; PARTLY settled |
| C21 | PERK | PRUC | Rank Upgrade Cost | u32, one per rank, between the rank's DESC and PRRF (PRUC = PRRF = PRRK in 608 of 608); always 02000000 | 1,337 in 608 of 608 records (1,231) | BGSPerk load 0x140CA2490: compared at 0x140CA2707, handler 0x140CA2729 stores it at +0x60 of the last rank element (0x140CA27E0); Powers menu update 0x1413DBDF0 (0x1413DCB87..0x1413DCC83) shows it as uUpgradeCost and sets bCanUpgrade | Read; Measured; SETTLED as the cost to reach that rank (currency Inferred) |
| C22 | ARMO | QUPA | Quality Upgrade Mods (BGSQualityUpgrade_Component) | OMOD FormID[size/4] in BFCB, QUPA, BFCE after PTT2; entry j is quality tier j+1; 20 bytes (5 OMODs), 3 distinct payloads | 144 in 144 records (134) | component load 0x140371660 calls 0x140371DE0 (zeros skipped); 0x1417CEDA0 returns the tier's mod; 0x1417D1280 gives the item's quality | Read; Measured 720 of 720 ordered; SETTLED |
| C23 | WEAP | QUPA | Quality Upgrade Mods (BGSQualityUpgrade_Component) | the same BFCB, QUPA, BFCE block; 24 bytes (6 OMODs) in 70 records, 16 bytes (4) in 2 (SFFL Coachman_Bobby and MagPulse_Fanisha) | 72 in 72 records (51) | the same routines (form type 0x30); a tier past the array returns no mod | Read; Measured 428 of 428 ordered; SETTLED |
| C24 | KYWD | WFIR | Adaptive Trigger: Fire (BGSAdaptiveTriggerData_Component) | 4 x u8 [enable (runtime), start, end, strength <= 8] in BFCB, WFIR, WAIM, BFCE right after EDID; default 00 02 03 01 | 19 (19; Starfield.esm only) | component load 0x14036C220: compared at 0x14036C26F, stored at component+8 (0x14036C2FF); 0x141A583E0 sends it under PrimaryAttack or WeaponGroup1 | Read; SETTLED as layout and routing (start, end, strength names Inferred) |
| C25 | KYWD | WAIM | Adaptive Trigger: Aim (BGSAdaptiveTriggerData_Component) | the same as WFIR | 19 (19; Starfield.esm only) | compared at 0x14036C264, stored at component+0xC (0x14036C38C); sent under SecondaryAttack or WeaponGroup2 | Read; SETTLED as layout and routing (names Inferred) |

Facts behind each row (Read unless marked; the rival readings each fact refutes follow it):

- C18 ARMA FLLD. TESObjectARMA's load is vtable 0x144B845D8 slot 17, 0x140A77370 (RTTI). The verifier's symbolic
  dispatch census follows the cmp, sub and add chains and the one jump table (0x140A789B5, base ONAM): 72 signatures,
  neither FLLD nor XFLG. No FLLD or XFLG bytes occur in any data section; no function reached by direct calls within
  depth 3 (177 functions) holds either immediate; the chunk-id readers in that set (0x1405E0930 the BFCB loop,
  0x1405B86C0, 0x1405E0F50) do not dispatch on either; ARMA has no virtual component-load call (+0x40); the MOD2 handler
  0x140A775CF reads one string, calls 0x1405EF040 and does not read ahead. ARMA+0x90 is an array of TESModel (0x28
  bytes, eh-vector constructor at 0x140A76755, element constructor 0x140444CD0), which sets TESModel+0x18 = 1 at
  0x140444CF9; +0x18 is the field the generic TESModel loader 0x1405F1A90 fills from FLLD in other records
  (0x1405F1B0F..0x1405F1B2E: 4 bytes, and any bit above bit 3 resets it to 1). Every ARMA model therefore keeps the
  light layer 1, which equals all 7,428 stored values (Measured). Near misses: read through a sub-chain the immediate
  scan misses (refuted by the census); read through a read-ahead helper (refuted by the verifier's read-ahead search); a
  FormID (1 would name STAT 0x000001; refuted: the value is constant and has no reader). The skip rests on absence: a
  reader that re-scans the raw record bytes outside the form load (a save or editor path) would not be caught; the
  verifier tested this weakest link beyond the investigator's scan and it held. ARMO's top-level FLLD (2,336 instances,
  all 1), which is not one of the eight, is skipped by the ARMO loader too.
- C19 and C20 XFLG. TESModel+0x1D, the model-flags byte, is one field with three source keys: MODD in the generic
  TESModel loader, XFLG in WEAP (dispatched at 0x140AA4588; the handler 0x140AA4658 gets the model component through
  0x1405DDD10 and reads 1 byte into its +0x1D) and MOnF in ARMA (above). This matches xEdit's generic-model XFLG, a u8
  of model flags (wbDefinitionsSF1.pas:7419). In ARMA and ARMO, XFLG always sits immediately before an MOnF and equals
  it, 380 of 380 and 71 of 71, and no MOnF lacks a preceding XFLG (Measured, 451 of 451). Holders (Measured, EditorID
  word match): ARMA value 0x01 is head-wear in 112 of 114, 0x02 non-head in 258 of 261; the ARMO holders are spacesuit
  helmets and packs, and some hats. The bit names 0x01 Has FaceBones Model and 0x02 Support Model Only Swap are xEdit's
  (wbModelFlags, :4446): Inferred, and no test of either bit was found (O-13). Near misses: flags independent of MOnF
  (refuted: equal in every instance); an ARMO-specific flag (refuted: always 0x02 and identical to MO2F or MO4F).
- C21 PERK PRUC. The handler at 0x140CA2729 reads min(size, 4) bytes, zero-padded, as a u32 into +0x60 of the last
  element of the rank vector at BGSPerk+0x88/+0x90 (elements 0x68 bytes; begin + n x 0x68 - 8, store at 0x140CA27E0);
  PRRK at 0x140CA2B71 appends a new rank element. Default: the rank constructor (0x140CA01E6..0x140CA0217) sets +0x60 to
  FLOOR (vroundss imm 1) of the value of the form in the default object DefaultQuantumEssenceUpgradeCost_DO (slot
  0x145ED3168 = DO object 0x145ED3120 + 0x48, registered at 0x1400E6550), or to 2 when that form is null (0x140CA0210).
  No DFOB with that EditorID exists among the 1,273 DFOB records (Measured), so the default is 2 (Inferred: it assumes a
  DFOB binds by EditorID); every retail value is 2. Use: the Powers menu update 0x1413DBDF0 first seeds +0x160 from
  0x140CA0510 (the default-object value or 2); at 0x1413DCB87..0x1413DCC83, with r the player's current rank of the
  perk, it sets bIsMaxRank (+0x1A0) when the rank count equals r, else takes cost = rank[r].+0x60 into uUpgradeCost
  (+0x160) and sets bCanUpgrade (+0x180) = (uEssence >= cost) (0x1413DCC80). The bindings are registered at 0x1413E0D60
  (uUpgradeCost), 0x1413E0D77 (bCanUpgrade), 0x1413E0D8E (bIsMaxRank) and 0x1413DE2F9 (+0x60 uEssence, value at +0x78,
  next to sQuantumEssenceDescription); the menu string is PowersMenu. The cost read is the one stored on the rank being
  bought; rank 1's PRUC (element 0) is never read by this code, so for the 407 single-rank perks this reader never
  consumes PRUC. 28 records have 10 ranks, 24 of them ArtifactPower_*_Rank perks (Measured). The PRUC immediate occurs
  only in 0x140CA2490. Near misses: a FormID or a flag set (refuted: a u32 cost compared against a count, constant 2
  equal to the code default); a per-perk value (refuted: stored into the rank the preceding PRRK opened).
- C22 and C23 QUPA. BGSQualityUpgradeFormComponent's load is vtable 0x144B01EA8 slot 8, 0x140371660; at 0x140371686 a
  QUPA chunk calls 0x140371DE0(file, component+8), which reads size/4 u32 FormIDs only when the size is a nonzero
  multiple of 4 (0x140371DFC..0x140371E11), SKIPS a zero FormID (0x140371E80..0x140371E84; later entries shift down a
  tier; no zeros in retail) and stores each kept entry as an unresolved reference fid x 2 + 1 into the array at
  component+8 (count at +8, data at +0x10). The QUPA immediate occurs in no other function. The type table at .data
  0x1458CEB08 (16-byte entries) gives ARMO 0x22, WEAP 0x30, ARMA 0x74, PERK 0x6A, OMOD 0x98, LGDI 0xCF. 0x1417CEDA0
  (GetQualityUpgradeMod in the lane's reports) applies to form types 0x22 and 0x30 and reads the default LGDI forms
  LegendaryUpgradesArmor_DO and LegendaryUpgradesWeapon_DO (registered at 0x140135770 and 0x140135730; slots 0x145EFE6C8
  and 0x145EFE670; their DFOBs point to LGDI 001336C3 DefaultLegendaryArmor and 0015E76A DefaultLegendaryWeapons,
  Measured). It rejects tier >= LGDI+0x1B8; when the item's component exists with a count above 0 it returns entry[tier]
  for tier < count and no mod for tier >= count; the LGDI per-tier table (+0x1C0, 32-byte entries,
  0x1417CEE9A..0x1417CEEB4) is used only when the component is missing or empty. 0x1417D1280 computes the item's
  quality: from tier count - 1 down to 0, the first tier whose mod is attached to the instance (extra data type 0x33,
  test 0x140403640) gives tier + 1; none attached gives 0. Measured: entry j names the OMOD whose EditorID ends in
  Quality_0(j+1) in 1,148 of 1,148 entries, none unresolved (this needs case-insensitive master names: the SFBGS plugins
  list "starfield.esm"). The three ARMO payloads are mod_Armor_Spacesuit_Quality_01..05, mod_Armor_Helmet_Quality_01..05
  and mod_Armor_Backpack_Quality_01..05 (holders: spacesuits, helmets, backpacks); the WEAP payloads are
  mod_<Weapon>_Quality_01..06 on the named player weapons. Near misses: an unordered mod pool (refuted: indexed by tier,
  and the names line up in every entry); a per-weapon list of unrelated mods (refuted the same way).
- C24 and C25 KYWD WFIR and WAIM. BGSAdaptiveTriggerDataComponent's load is vtable 0x144B01870 slot 8, 0x14036C220 (the
  body continues at 0x14036C255); it presets its buffer to 0x01030200 (bytes 00 02 03 01, 0x14036C235), and each key
  reads min(size, 4) bytes: a short read zero-fills the remainder and does not fall back to the default. Routing: the
  getter is 0x141A70730; 0x141A583E0 runs per frame, presets the fire buffer and the aim buffer to 0x01030200 and fills
  them from the first keyword-bearing form that has the component: on foot from the weapon (0x141A70B00 calls
  0x141A58A90, which copies both), in a ship WeaponGroup1 gets WFIR (0x141A70780, 0x141A58930) and WeaponGroup2 gets
  WAIM (0x141A70940, 0x141A589E0), in a vehicle 0x141A70CF0 calls 0x141A58B70. The copiers replace byte 0 with the
  bAdaptiveTriggersEnabled:Interface setting (0x145F470B0, value at 0x145F470B8, registered at 0x1401C74E8). The fire
  buffer is sent under PrimaryAttack or WeaponGroup1, the aim buffer under SecondaryAttack or WeaponGroup2 (event
  getters 0x1412BB570, 0x1412B9550, 0x1412BB600, 0x1412BDB30). 0x1422D7930 validates: when [this+0x60] == 1 an enabled
  effect needs b3 != 0 and b1 < b2 (0x1422D7976..0x1422D7983); when [this+0x60] != 1 every enabled effect is dropped;
  button 9 maps to trigger 0 and button 10 to trigger 1, and the call goes through device vfunc +0x80. In
  BSPCDualSenseGamepadDevice (vtable 0x144D5BD70; the base classes have a stub there) that is 0x142300490: mode 2 if b0
  != 0, else 0, with parameters [b1, b2, min(b3, 8)] into slot 1 or 2, through 0x14373CA60, which returns 0x80920005 and
  0x80920003. Measured: the holders are 11 WeaponTypeDisplay_* keywords, 5 Spaceship*Weapon keywords and
  VehicleWeaponControllerFeedback_1..3, and the other 6,946 keywords have no such block; b0 is 0 in all 38 values, b1 2
  or 3, b2 3, 4, 6 or 8, b3 1 to 8, b1 < b2 in all 38; the 8 ship and vehicle WAIM values equal the code default 00 02
  03 01; WeaponTypeDisplay_Rifle holds WFIR 00030608 and WAIM 00020803. The WAIM and WFIR immediates each occur in the
  component loader and in one other function (WEAP-side). Near misses: xEdit's WEAP structs Aim and Firing
  (wbDefinitionsSF1.pas:19831 and :19926) or the OMOD property (:3730) applied to KYWD (refuted: KYWD's are 4 bytes read
  by a different component loader); a FormID (it would name a REFR; refuted: consumed byte by byte).

Corrections by the verifier (they replace the investigator's figures, and the text above uses them):

- PRUC's default is FLOOR (vroundss imm 1) of the default object's value, not a rounding; else 2.
- The Powers menu reads the cost stored on the rank being bought (element r for current rank r), not "the cost of the
  next rank"; rank 1's PRUC is never read by that code.
- QUPA skips zero FormIDs.
- 0x1417CEDA0 returns no mod, not the LGDI table, for a tier past a nonempty QUPA array; the LGDI table serves only a
  missing or empty component.
- The trigger validation also drops every enabled effect when [this+0x60] != 1.
- The investigator's "158 functions" holding the FLLD or XFLG immediates is 30 by function root (27 for FLLD, 29 for
  XFLG); the conclusion is unchanged.
- The dispatched-but-never-in-retail lists differ slightly; the verifier's v18_census.txt is the one recorded below.
  Where the two differ in an address or a count, the verifier's is written: the ARMA jump table at 0x140A789B5, the PRUC
  default object registered at 0x1400E6550, 58 signatures in ARMO's dispatch (the investigator counted 57).

Community layouts and the other keys (Read):

- xEdit SF1 e0e529a2 (2025-12-21) declares none of the eight for these records. wbFLLD (wbDefinitionsSF1.pas:4465) names
  FLLD Light Layer with default 1, matching the constructor; the generic model's XFLG is u8 model flags (:7419); ARMO
  (:7757) and ARMA (:7852) put FLLD and XFLG in SetIgnoreList, which agrees with the game skipping them. BMT's generator
  does not carry SetIgnoreList, which is why BMT reports them as undeclared. There is no PRUC or QUPA in xEdit Core
  (wbDefinitionsSignatures.pas included) or in fo76utils.
- The only key that a loader dispatches, that retail records hold and that BMT's layout lacks is PERK PRUC; the
  component keys retail holds and BMT lacks are QUPA (ARMO, WEAP) and WFIR and WAIM (KYWD). Dispatched, never in retail,
  absent from BMT (v18_census.txt, not analyzed): ARMA BOD2 BSMB BSMS DEFL MO2S-MO5S MO2T-MO7T MO6F MO7F OBLT OBML OBND
  OBTE ODTY PTIT PTRN PTT2 PTTA SNBH SNTP XALG; ARMO APGD AVMG DEFL MO2C MO2T MO4C MO4T OBLT OBML PTIT PTRN PTTA SNBH
  SNTP XALG; PERK BFCB CNDD DEFL FNAM OBLT OBML OBND OBTE ODTY OPDS PTIT PTRN PTT2 PTTA SNBH XALG; WEAP APGD BLMS DEFL
  MLM3 MLM4 MODD MODS MODT MOSD OBLT OBML PTIT PTRN PTTA SNBH SNTP; KYWD DEFL OBLT OBML OBND OBTE ODTY PTIT PTT2 PTTA
  SNBH SNTP XALG. Sub-readers (PRKE entries, the WEAP W* structs, KYWD helpers) were not followed, so "not dispatched"
  is not "not read" for those.

Open (continuing section 8): O-13 no consumer was found for the TESModel+0x1D bits 0x01 and 0x02 or for FLLD bits 0 to
3; their names are xEdit's (Inferred). O-14 where the PRUC cost is deducted, and whether any non-power perk's PRUC is
ever read (the search for +0x60 readers covered only functions holding the /104 division constant). O-15 which LGDI
subrecord fills the tier count (+0x1B8) and the per-tier table (+0x1C0), and therefore whether the two 4-entry SFFL
weapons hit tiers with no mod (no mod for tier indices 4 and 5, quality tiers 5 and 6, if the count is 6: Inferred).
O-16 the role of b2/9 (constant 0x144F040EC) that 0x141A583E0 writes to +0x48 of a per-trigger object. O-17 0x14373CA60
was not traced into the HID report. Inferred, not Open: the currency Quantum Essence (the strings uEssence,
sQuantumEssenceDescription and DefaultQuantumEssenceUpgradeCost_DO); the default 2 (a DFOB binding by EditorID); mode 2
as the libScePad WEAPON effect and its parameters as start, end and strength (the device class name, the error codes
0x80920005 and 0x80920003 and the public SDK shape).

For the gate (R-G1, R-G2): the eight keys can now be declared. ARMA FLLD (u32 x6, one per model slot MOD2 to MOD7), ARMA
XFLG (u8 before each MOnF) and ARMO XFLG (u8 before MO2F or MO4F) are stored by the editor and skipped by the game; PERK
PRUC (u32 per rank), ARMO and WEAP QUPA (an OMOD FormID array in BGSQualityUpgrade_Component) and KYWD WFIR and WAIM (4
x u8 each in BGSAdaptiveTriggerData_Component) carry the meaning read above. xEdit's WEAP WAIM and WFIR structs are not
KYWD's: in KYWD both keys are 4 bytes of adaptive trigger data. BMT does not decode them yet: StarfieldSchemaGate still
holds ARMA, ARMO, WEAP, PERK and KYWD out, and they stay held out until a package declares the keys and BMT's own
decoder passes rule R-G2 on every record of them in every present master.
