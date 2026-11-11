# Starfield record layouts from xEdit SF1 (SF-SCHEMA)

Status: landed with the SF-SCHEMA package (commit `575b80b96`). Layouts are xEdit's
`wbDefinitionsSF1.pas` at checkout e0e529a2 (with `wbDefinitionsCommon.pas` and `wbInterface.pas`), a FORMAT ORACLE:
every field name, enum and flag below is xEdit's. Nothing was read in Starfield.exe. Evidence:
`TestOutput/re-wave-20261029-newgen/SF-SCHEMA/` (re/ the investigator, verify/VERDICT.md the independent verifier,
design/ the design and its measurements). Only the verifier's CONFIRMED claims are facts here; its corrections replace
the investigator's figures, and the ablation numbers (C16) are not quoted.

Labels: Read, Measured, Ported (the C# generator re-implemented in Python and run), Inferred, Assumed, Open.

## 1. What changed

- `tools/EsmSchemaGen` reads the SF1 constructs (forms P1 to P10) and emits `StarfieldSchema.g.cs` with
  `emit wbDefinitionsSF1.pas ... StarfieldSchema`. Rule P11: every form is gated on the game being SF1, so the seven
  committed schemas lower exactly as before (GeneratorIdentityRealFileTests compares each against HEAD's generator
  output, recorded before the change). `emit-all` is never run for this change: it would rewrite the committed schemas,
  which predate the HEAD generator (C1).
- The records view decodes the Starfield types in `StarfieldSchemaGate` (115 at design time; the final count is the
  constant's) through Starfield-only decoder rules R-D1 to R-D8; every other Starfield type lists by EditorID and name.
- Starfield is schema-primary (owner call 7.1): its typed GMSTs and its typed dialogue ride the bridge.
- Starfield localized strings take Fallout 4's loader classes (R-D7).

## 2. Facts (CONFIRMED by the verifier)

| id | fact | control (near miss) |
|---|---|---|
| C2 | HEAD's generator on SF1: 186 records, 16 lost, 6 parse failures (NPC_ "Int64", BMOD "Pointer", PNDT "E24", STBH "[", GPOF, GPOG), REFR, ACHR and the placed-projectile records unseen, 3,987 raw members (Ported, Read) | the port reproduces the committed raw counts |
| C3 | `LastList` takes a trailing index list or `[]` as the member list: 46 / 39 / 47 empty structs in the committed FO76 / FO4 / Skyrim schemas | code read |
| C4 | `itu8` lowers to U32 at HEAD: GRAS DNAM stored 38 on 189 of 189, LCTN DATA stored 8 on 6,017 of 6,017 | case-sensitive reading: 41 and 14 bytes, 0 matches |
| C5 | with the forms: 202 records, 0 disagreeing instances on all 14 masters; 8 undeclared keys (8,529 instances: ARMA FLLD 6,636, PERK PRUC 1,231, ARMA XFLG 374, ARMO XFLG 65, ARMO QUPA 134, WEAP QUPA 51, KYWD WAIM 19, WFIR 19) | committed FO76 schema: 106 keys / 292,599 instances; FO4: 90 keys / 364,093 |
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
  BIOM, BMOD, BNDS, BPTD, CAMS, CHAL, CLAS, CLFM, CLMT, CNDF, COBJ, COLL, CPTH, CSTY, DEBR, DFOB, DIAL, DLBR, DMGT, DOBJ,
  EQUP, FACT, FLST, FSTP, FXPD, GBFT, GCVR, GLOB, GMST, GPOF, GPOG, GRAS, HDPT, IDLE, IDLM, INNR, IPDS, IRES, KEYM, KSSM,
  LAYR, LCRT, LCTN, LENS, LGTM, LSCR, LTEX, LVLB, LVLP, LVSC, MAAM, MATT, MESG, MOVT, MRPH, MUSC, MUST, NAVI, NOCM, OMOD,
  OSWP, OTFT, OVIS, PCBN, PCCN, PCMT, PGRE, PHZD, PMFT, PTST, RACE, REGN, REVB, RSGD, RSPJ, SCCO, SCOL, SDLT, SECH, SFBK,
  SFPC, SFPT, SFTR, SMBN, SMEN, SMQN, SOUN, SPCH, SPEL, SPGD, STAG, STBH, STMP, STND, TRAV, TRNS, TXST, VTYP, WATR, WBAR,
  WKMF, WWED, ZOOM. `EsmSchemas` serves only these for Starfield. PGRE and PHZD are gated but are placement children the
  schema parser does not list.
- Held, with blockers: INFO, NPC_, LVLI, LVLN, PACK, TMLM (VMAD only; O-1); WTHR (PNAM from a sibling path) and PERS
  (DAT2 over the verifier's cap; O-2); STDT and PNDT (HoudiniData PCCC); KYWD (19 records carry
  BGSAdaptiveTriggerData_Component), ARMA, ARMO, WEAP, PERK (the 8 undeclared keys; owner call 7.5); the blob families
  REFL, NVNM, RDIF, PCCC, PTCL, XNSE, WRLD CLSZ/OFST, LGDI, and the component keys VLMS and STRD (O-3).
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
types, recomputed from the final gate); component blocks (1,690, and 2,109 over the 14 for the 115); GMST arms (`s`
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
  what it finds). SA-3: the record-level out-of-order fallback is HEAD's map, counted. SA-4: signature count paths (KSIZ)
  are not enforced. SA-5: `wbSimpleRecords` and `wbRemoveOffsetData` are false. SA-6: VMAD stays opaque. SA-7: the 8
  undeclared keys stay raw. SA-8: GUIDs show as 16 bytes; length-prefixed strings as ASCII. SA-9: the decoder rules are
  Starfield-only, so Fallout 4, Fallout 76 and Skyrim keep their single-element arrays and raw GMST DATA (owner call
  7.2). SA-10: Starfield dialogue is the typed New Vegas-shaped parse. SA-11 (package): an unsigned union with a named
  decider BMT does not implement (SCEN's wbRUnion deciders) is resolved by signature like wbRUnion; a template `if` whose
  condition cannot be decided takes its THEN branch; an inline union whose decider BMT does not implement but whose arms
  share one width reads its first arm (HEAD's representative read) and is counted Opaque.

## 8. Open

O-1 VMAD reader. O-2 WTHR PNAM and PERS DAT2. O-3 procedural blobs and VLMS/STRD. O-4 the 8 undeclared keys (need
Starfield.exe). O-5 position-ambiguous keys outside the gate. O-6 localized kinds beyond the measured keys (ARMO FULL's
85 ids in no English table). O-7 24-byte OBND into `GenericEsmRecord.Bounds` (owner call 7.6). O-8 varint and terminator
arrays. O-9 the build cost of the generated file. O-10 the investigator's unverified counts stay unused. O-11 the order
of LENS DNAM. O-12 count paths with a path separator.
