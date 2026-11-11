# Fallout 4 and Fallout 76 record profiles: what QUST, WEAP, ARMO and NPC_ details read

Date 2026-10-29 (FO4-PROFILES). Executables, as the verifier names them:

- **A**: the 2019 symbol exe, Fallout 4 1.10.155, with its PDB. VA = 0x140001000 + the PDB [0001:x] offset.
- **B**: the Steam exe, Fallout 4 1.11.240 (clear .text). A rule read in A is claimed for B only where the
  transferred function was confirmed there by RTTI vtable slot or call graph.

Fallout 76 has no executable here, so every Fallout 76 statement is Measured over the data with its engine meaning
Inferred. Labels: Read (code, with the address), Emulated, Measured (counted over the retail masters), Inferred,
Assumed, Open. Only claims an independent verifier CONFIRMED are stated as rules; a claim read by the design review or
the stager but not by the verifier says so.

## 1. What BMT showed before

Each profile received the record's game but read New Vegas field names. On Fallout4.esm: QUST priority 0, flags 0x00
and delay 0.00 on all 1,336 quests (they have no DATA), no stages and every objective "(no text)"; WEAP damage, value,
weight and clip 0, attack speed 1.00 and the type through New Vegas's enum (9 = "Launcher"); ARMO DR 0, DT 0.0 and
biped flags 0; NPC_ "Level 1000" for a PC level multiplier NPC.

## 2. What the game does

### QUST (TESQuest::Load, vtable slot 9 in A and B)

| id | rule | label |
|---|---|---|
| Q1 | DNAM, 12 bytes (on 1,909 of 1,916 retail QUST): u16 flags +0, u8 priority +2, f32 delay +4, u8 type +8 into QUEST_DATA {delay +0, flags +4, priority +6, type +7}; no other byte is read | Read A 0x1405D4F99 to 0x1405D5025, B 0x1406691F1 to 0x14066928B; cvdump QUEST_DATA |
| Q2 | a legacy 12-byte DATA: flags = the zero-extended byte +0, priority +1, delay +4, type +8 | Read A 0x1405D5145, B 0x140668E4A; Measured: DATA on 0 retail QUST |
| Q3 | named flag bits (A's accessors): 0 QEnabled, 1 GetCompleted, 2 QAddIdleToHello, 3 GetAllowRepeatStages, 4 GetStartsEnabled, 5 GetDisplayedQuestStarted, 6 GetFailed, 7 QWaitingOnStage, 8 QRunOnce, 10 QWarnOnAliasFillFailure, 11 GetActive, 12 QRepeatsConditions, 13 QKeepInstance, 14 QWantDormant, 15 QHasDialogueData; bit 9 has no accessor. QUEST_TYPE 0 QTYPE_NONE to 10 QTYPE_DLC03 (11 COUNT) | Read A only (not transferred to B) |
| Q4 | Fallout4.esm: priority nonzero on 1,191 of 1,336 (30 x360, 50 x346, 0 x145, 70 x75, ...); delay 0.0 on all; MQ101 0x0500 / 85 / type 6 | Measured |

Stream order: when a record carries both DATA and DNAM, the later chunk wins (Inferred from the chunk loop; 0 retail
records carry both).

### WEAP (TESObjectWEAP::Load)

| id | rule | label |
|---|---|---|
| W1 | DNAM goes to Data::Load, FNAM to the ranged data, DAMA to BGSTypedFormValuePair::Load (pDamageTypesA), CRDT to LoadCriticalData; DATA only below form version 0x36. Every retail WEAP is form version 131 | Read A (table 0x14034C038), B (slot 9 0x140476D10); Measured |
| W2 | DNAM at version 131: +0 ammo, +4 speed, +8 reload speed, +12 reach, +16 min range, +20 max range, +40 skill (AVIF), +44 resistance, +48 flags, +52 u16 capacity, +54 type, +55 secondary damage, +59 weight, +63 value, +67 u16 base damage, ... +124 stagger; bytes 128 to 131 are never copied | Emulated in A (0x1403497E0) and B (0x140474E70), identical |
| W3 | CalculateAttackDamage: float(base damage), plus the ammo's damage when its ammo argument is set; with no ammo and type 9 (WEAPON_GUN) it returns the secondary damage instead. The ammo is an argument, not a field the function reads from the weapon: CalcWeaponDamage passes its own third argument (A 0x14065F058 mov rbp, r8; 0x14065F131 mov rdx, rbp), and the callers that supply it are not traced, so taking it to be the weapon's DNAM ammo (+0) is Inferred | Read A 0x14034D060 (the body) and A 0x14065F137 (the CalcWeaponDamage call); B 0x140479690 a structural match only |
| W4 | Fallout4.esm: base damage nonzero 184 of 252; the type is 9 x141, 0 x40, 1 x36, ...; capacity above 255 on 8 | Measured |
| W5 | WEAPON_TYPE: 0 HAND_TO_HAND, 1 ONE_HAND_SWORD, 2 ONE_HAND_DAGGER, 3 ONE_HAND_AXE, 4 ONE_HAND_MACE, 5 TWO_HAND_SWORD, 6 TWO_HAND_AXE, 7 BOW, 8 STAFF, 9 GUN, 10 GRENADE, 11 MINE (12 COUNT), the schema's Animation Type order; InstanceData eType (+0x137, T_RCHAR) is that enum by name, as the quest type and the template-use flags are theirs | Read (cvdump of A's PDB; the verifier's W4) |
| CRDT | +0 to fCriticalDamageMult, +4 to fCriticalChargeBonus, +8 to pEffect at form version 0x75 and up | Read A 0x14034A2E8 to 0x14034A3E9 by the design review and by the stager, not by the verifier |

DAMA (WEAP and ARMO): BGSTypedFormValuePair::Load clears the list, then reads chunk size >> 3 entries of (u32 DMGT
FormID, u32 value) from form version 0x5E (below it the value is a u16), skipping FormID 0; a remainder is ignored (Read
A 0x1401556AA to 0x1401557AA by the design review and the stager). Fallout 4: 670 entries, every FormID a DMGT
(Measured). Fallout 76 stores 12-byte entries: 1,696, every FormID a DMGT, where an 8-byte stride leaves 1,184 of 1,776
that are not (Measured).

### ARMO (TESObjectARMO::Load)

| id | rule | label |
|---|---|---|
| A1 | DATA, 12 bytes: u32 value +0, f32 weight +4, u32 health +8 | Read A 0x140331F13, B 0x140461BB9 |
| A2 | FNAM to InstanceData::Load: u16 rating +0, u16 addon index +2, u32 stagger +4 from form version 0x63; the rating is scaled by 0.01 below version 0x44; DAMA to pDamageTypesA. Every retail ARMO is version 131; the rating is nonzero on 441 of 1,027 | Read A 0x14033215A to 0x140331150; B inlined 0x140461DFC to 0x140461ED6, DAMA 0x140461B51 to 0x140461B67 |

### NPC_ (TESNPC::Load, TESActorBaseData)

| id | rule | label |
|---|---|---|
| N1 | ACBS, 20 bytes, copied raw into ACTOR_BASE_DATA {flags +0, XP offset +4, level +6 (u16), calc min +8, calc max +10, disposition +12, template-use flags +14, bleedout +16} | Read A 0x1405B06B6, B 0x1406506BD; 20 bytes on every Fallout 4 and Fallout 76 NPC_ |
| N2 | GetLevel: flag bit 7 clear, the stored level; set, trunc(level x 0.001 x the player's level), raised to the minimum when that is nonzero and the result is below it, else capped at a nonzero maximum | Read A 0x1401497E0 (0.001 at 0x142C4B194), B 0x14030A7E0 |
| N3 | CopyFromTemplateForms (TESNPC slot 115): under Stats (bit 1) the template's level, bit 0x80, minimum, maximum, XP offset, bit 0x40000 and bleedout; under Traits (bit 0) bits 0x1 (female) and 0x80000, race and voice | Read A 0x1405B81A0, B 0x1406580A0 |
| T1 | GetTemplateForm: flag n set gives TPTA entry n (ppTemplateFormA[n], +0x38) when nonzero, else TPLT (pBaseTemplateForm, +0x30); clear gives none. TESNPC::Load copies TPTA's 13 FormIDs into that array in order. CopyFromTemplateForms runs only when GetUsesTemplate holds (the template-use flag word nonzero and TPLT or any of the 13 TPTA entries nonzero) or its caller passes a template, and returns at once when QCopiedTemplate (flag bit 15) is set, so a record with TPTA and no TPLT is copied | Read A 0x140148880 (design review and stager), A 0x1405AF79E to 0x1405AF7FA, A 0x140148A80 (GetUsesTemplate), A 0x1401487E0 (QCopiedTemplate) and the entry test at A 0x1405B81DC to 0x1405B81FA (stager); not verified independently |

Fallout4.esm: 168 PC level multiplier NPC_ (level 1000 x136, 750 x20, ...); Stats with a template 1,973 under T1
(1,972 under a TPLT-only gate: 000C97C7 has no TPLT and TPTA entry 1 = 0000365D), Traits 1,502 (Measured).

### Fallout 76 (data only)

QUST: DATA 20 bytes on 2,270, DATA 16 bytes on 8, DNAM 12 bytes on 3. WEAP DNAM 170 bytes on 1,561 (base damage at +81
in the Fallout 76 schema's layout). ARMO DATA 12 bytes and FNAM 12 bytes with bytes 8 to 11 zero on 5,662. NPC_ ACBS
20 bytes on 6,552; 232 PC level multiplier NPC_ (level 100 x207); the scale is Open.

## 3. What BMT does (Fallout4ProfileFields and a branch at the top of each profile's Build)

Only `BethesdaGame.Fallout4` and `BethesdaGame.Fallout76` reach the branch; every other game keeps the earlier code
path and output.

- **QUST.** Priority, Flags, Delay Time and Type from DNAM (Q1), a legacy DATA by its own offsets (Q2), the last chunk
  winning. Flags print "0x0500 (Run Once, Warn on alias fill failure)" with the schema's labels for the bits A names; a
  set bit 9 prints "bit 9". Types 0 to 10 print "Miscellaneous (6)"; 11 and up print the number. Stage indexes are read
  through the INDX struct; an objective's text is NNAM "Display Text". Fallout 76: a 12-byte DNAM takes Fallout 4's
  offsets with the flags in hex only and the type as a number; a DATA (20 or 16 bytes) is shown as "General (stored)",
  its bytes in hex.
- **WEAP.** Fallout 4: Type ("Gun (9)": W5's 0 to 11 by the schema's Animation Type names, 12 and up the number),
  Equipment, Skill (an AVIF link when nonzero), Damage (+67), Attack Speed, Clip Size (the whole u16), Min and Max
  Range, Critical Damage Multiplier and Charge Bonus (CRDT), Weight, Value, Ammo, Critical Effect, Impact Data Set, the
  typed damage list. Secondary Damage shows only for type 9 with no DNAM ammo (W3; the ammo argument taken to be the
  DNAM ammo, Inferred).
  Not shown: Shots / Sec, DPS, Health, the strength and skill requirements (no such fields). Fallout 76: the schema
  decodes the 170-byte DNAM as a struct and stops at a non-uniform union at +119, so the bytes are no longer in the
  tree; "Data (stored)" lists its schema fields as "label = value" (integers and floats as stored, uint values such
  as FormIDs in hex, nested structs in braces, the 51-byte tail in hex) without claiming an engine meaning. CRDT keeps Fallout 4's rows;
  DAMA is shown stored.
- **ARMO.** Armor Rating (FNAM +0, unscaled), Weight, Value and Health (DATA), Equipment Type, the typed resistance list
  (Fallout 76: stored). No Damage Threshold, Damage Resistance, Biped Flags or General Flags.
  The modern presentation rows read male and female world-model filenames from MOD2 and MOD4.
  MODL is an armor-addon reference for these games; only the older-game branch treats it as a model filename.
- **NPC_.** Fallout 4 with bit 7: "Level Multiplier (stored)" (level / 1000), "Level (encoded)", "Minimum Level",
  "Maximum Level"; Fallout 76 the same without the multiplier. "Actor Flags" in hex; "Template Flags" by the PDB enum's
  names (Fallout 76: hex); Fallout 4 "Template Overrides" names the rows a template replaces under T1, without
  resolving the template.

## 4. Stated approximations

- **SA-1.** No form version reaches a profile, so the x0.01 rating arm below version 68, the WEAP DATA path below 54
  and the u16 DAMA value below 94 are not applied; every retail WEAP and ARMO is version 131.
- **SA-2.** Stream order between DATA and DNAM is Inferred (0 retail records carry both).
- **SA-3.** WEAP FNAM's field order is xEdit's (Assumed); CRDT's is read in A (design review and stager).
- **SA-4.** A templated NPC shows its stored values and the "Template Overrides" row; its effective level is not
  resolved. Over the seven Fallout 4 masters, following the template chain under T1's rule (the chain Inferred), 88 of
  the 2,947 TU_STATS records with a TPLT differ from their template statically, 1,128 equal it and 1,731 go through a
  leveled list chosen at run time (Measured by the verifier).
- **SA-5.** The quest flag, quest type, weapon type and template-use names are read in A; B is Inferred to keep them.
  Weapon type 12 and up, stagger and every Fallout 76 bit and value are shown raw.
- **SA-6.** Fallout 76 takes Fallout 4's reading only where the stored layout is measured unchanged; its engine meaning
  is Inferred. Changed layouts show what is stored.
- **SA-7.** The secondary damage row follows CalculateAttackDamage's one branch that reads it (type 9, no ammo). The
  function's ammo is an argument; BMT takes it to be the weapon's DNAM ammo (Inferred: CalcWeaponDamage passes its own
  third argument, and its callers are not traced). Any other consumer is Open.

## 5. Open

- Quest flag bit 9 (53 retail records): no accessor found.
- The B transfer of the quest flag names (an accessor scan in B).
- How DAMA values combine with the base damage and the rating in a hit, and which AMMO field the attack adds.
- Which ammo reaches CalculateAttackDamage: the callers of CalcWeaponDamage (its third argument), CalcBashDamage and
  HitData::ReduceDamage are not traced, so the Secondary Damage gate's "no DNAM ammo" is Inferred.
- What SetFormValue does with a DMGT FormID repeated inside one DAMA (BMT lists every entry).
- Fallout 4 stage flags: INDX's own u8 at +2 is not read in the executable; BMT keeps the QSDT rule.
- Whether TESNPC::Load keeps a stored template-use bit 15 (TU_COPIED), which would make CopyFromTemplateForms skip
  the record: the bit is stored on 0 of 4,369 Fallout 4 NPC_ (Measured), so BMT ignores it.
- Every Fallout 76 engine meaning, its PC level multiplier scale and its DATA20 flag bits 16 and up (2,144 records).
- An independent verification of T1 (GetTemplateForm, the TPTA copy, GetUsesTemplate and the CopyFromTemplateForms
  entry test) and of the CRDT and DAMA loader reads, and a trace of the callers that pass CalculateAttackDamage its
  ammo.

## 6. Evidence

- `TestOutput/re-wave-20261029-newgen/FO4-PROFILES/verify/VERDICT.md` (the verifier: capstone, cvdump, unicorn emulation
  of Data::Load in A and B, its own ESM walker).
- `.../FO4-PROFILES/design/measure.py` and `measure.txt` (the pins) and `.../review/design/REVIEW.md` (T1, CRDT, DAMA
  reads).
- `.../FO4-PROFILES/package-work/npc_template_walk.py` and `npc_template_walk.out.txt` (the template counts and the
  NPC_ near-miss digest).
- `.../FO4-PROFILES/package-work/dis_template_entry.py` and `dis_template_entry.out.txt` (capstone over A:
  GetUsesTemplate, GetTemplateForm, QCopiedTemplate) and `npc_bit15.out.txt` (stored bit 15 over the verifier's cache).
- Tests: `Fallout4ProfileSyntheticTests` (default suite) and `Fallout4ProfileRetailTests` (Bucket B: Fallout4.esm,
  NW.esm).
