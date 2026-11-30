# Xbox 360 ESM: field endianness measured per game

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## From Xbox 360 ESM Conversion

⚑ Since 2026-10-22 the decode-time overlay is GAME-SCOPED (`SubrecordSchemaRegistry.GetFixedLeLayout(game, ...)`,
which the records view's `SchemaRecordDecoder` asks for every big-endian subrecord): Fallout 3 and New Vegas read
these registrations (measured against both PC twins: no field they mark reads big-endian, though until `95be4c767`
the registrations missed three: the 68-byte PROJ DATA tail, below), Skyrim reads only
`SkyrimFixedLeFields` (ADDN DNAM +2 Flags 89/89, BPTD BPND +68/+72 impact data sets 12/12, WEAP DNAM +12 Flags
1,377/1,377), every other game none; a record with no game (`BethesdaGame.Unknown`) takes New Vegas's overlay
(Assumed: every production decoder passes the record's game, and a crash dump is pinned to New Vegas). ⛔ On Skyrim
the New Vegas offsets read WEAP DNAM's On Hit (+36) and CRDT's Effect (+12) little-endian and byte-swapped the weapon
Flags. Skyrim's other little-endian CANDIDATES (the RE census lists ARMA DNAM, BODT, ...) are unmeasured (Open) and wait
for the Skyrim converter. VMAD is big-endian throughout on the Skyrim Xbox 360 master (16,133 of 16,133; little-endian
0), read in the record's byte order by its own reader (`de98f8e60`), never through the overlay; its
quest-stage, perk-index and scene-phase headers are ONE 32-bit word (5,108, 9 and 686 of as many agree with PC by name;
read field by field, 543 of 5,108 stages). Skyrim's INFO fields are big-endian too: no console TRDT, NAM1, CTDA,
ANAM or ENAM field equals PC only read little-endian, and every one that equals PC does so read big-endian (2,279 CTDA
Parameter #2 values differ in content either way; measured 2026-11-29,
SPLIT-INFO-SCHEMA/measure/skyrim-field-order.txt), so no INFO field takes the overlay (`SkyrimFixedLeFields` has no
INFO entry). ⛔ ARMO DNAM (the armor rating) is neither: the console stores it as a big-endian u16 at +0 and two zero
bytes (2,762 of 2,762 equal PC read so); read as xEdit's s32, big- or little-endian, the 1,900 nonzero ratings are
wrong (big-endian 65,536 times too large), so the ARMO view reads the u16 (SkyrimItemProfileFields, SK-VIEWS-2). The
subrecords the decoder keeps raw are big-endian and the views read them in the record's byte order
(SkyrimRecordByteOrder): EITM 2,293 of 2,293 weapons and 2,167 of 2,167 armors, EAMT 2,273 of 2,273, the BODT slots
2,762 of 2,762 and armor type 2,753 of 2,753 (ARMO's BODT; ARMA's stays Open; 9 PC armors store an 8-byte BODT with
no type), CNTO 3,474 of 3,474 inventories of equal length; none of them reads equal little-endian. DIAL SNAM is stored
byte-reversed, a big-endian u32 equal to PC's little-endian one (15,037 of 15,037), and PACK PKDT/PSDT, DIAL DATA and
GMST DATA are big-endian (measured 2026-11-30 by FormID against the original PC master, SK-VIEWS-2 measure/analyze.txt
and x360-armo-rating.txt). The console stores most INFO records as two records with one FormID:
records-actors-dialogue.md, "Xbox 360 split INFO records".

Alternate textures (MODS, MO2S..MO5S, DMDS) on all three Xbox 360 masters: the COUNT follows the record (big-endian)
and every entry field (name length, TXST FormID, 3D index) stays LITTLE-endian. Only that reading tiles: Skyrim
2,492/2,492, New Vegas 532/532, Fallout 3 328/328 subrecords (all big-endian or all little-endian: 0). Fallout 3 and
New Vegas store many lists REVERSED against PC (140 and 300; Skyrim none); `AlternateTextureParser` keeps the stored
order, the converter swaps only the count. The harvest (records view, world view) went from 0 to 1,651 / 322 / 149
base records.

The New Vegas PS3 master (big-endian too) follows the same rule for the ARMO and ARMA biped lists: the count big-endian,
every entry field little-endian, and that reading tiles every list, none malformed (measured 2026-11-16;
FalloutArmorAlternateTextureRetailTests.ArmorListCensus, `cb7c95e9c`).

PROJ DATA of 68 bytes (every Fallout 3 projectile; 19 New Vegas 2010 PC and 17 2022 PC records) is the 84-byte layout
without Rotation X/Y/Z and Bouncy Mult: +56, +60 and +64 are Sound - Countdown, Sound - Disable and Default Weapon
Source, little-endian on the Fallout 3 Xbox 360 master (measured 2026-11-16 on every nonzero word of the three) like
Muzzle Flash - Light, Explosion and Sound before them (+20, +36 and +40: little-endian on all 24, 24 and 20 nonzero
words, big-endian on none, measured 2026-11-20 over the 52 projectiles paired by FormID with the Steam master,
TestOutput/matrix-plan-20261116/FO3-X360-PROJ/measure/proj_data_endianness.txt). ⚠ Light, +16, is zero on every Fallout
3 projectile, so its byte order on Fallout 3 is registered as on New Vegas, not measured. Until `95be4c767` the
conversion schema read rotation floats there, on every platform; the
three fields are now registered little-endian (`SubrecordItemSchemas.cs`, DATA/PROJ/68), so the overlay marks +16, +20,
+36, +40, +56, +60 and +64 for Fallout 3 and New Vegas (ProjectileShortDataSchemaTests; opt-in
ConsoleListOrderRetailTests reads the links on the Fallout 3 Xbox 360 and Steam masters).
Since `a15c6671a` the model leaves Rotation X/Y/Z and Bouncy Mult absent for a 68-byte DATA instead of
reading 0.0 (records-actors-dialogue.md).

List order. The Xbox 360 and PS3 masters of Fallout 3 and New Vegas store most NPC and creature inventories (CNTO with
its COED), faction lists (SNAM), spell lists (SPLO), head parts (PNAM), container inventories, ALOC, CDCK CARD, HDPT
HNAM, LSCR LNAM and REGN RDAT lists in the reverse of the PC masters' order, but not all (New Vegas X360 against the
2010 PC master: NPC inventories 2,170 reversed, 423 identical, 236 different in content; Fallout 3 X360 against Steam:
897, 151, 19). Packages, leveled entries, form lists, conditions, effects and script references are never reversed. The
two PC releases of New Vegas differ the same way on 81 NPC inventories, the little-endian 2011-2-15 prototype equals PC
1.0, and the PS3 master follows the Xbox 360 order (identical on 2,829 of 2,830 NPC inventories). Measured 2026-11-16 by
the package's read-only scripts; the NPC inventory and faction counts against PC are pinned by the opt-in
ConsoleListOrderRetailTests. BMT shows and uses every master's stored order; there is no PC order to restore
(ActorListStoredOrderTests, ConsoleListOrderRetailTests). Only the actor preview's armor choice depends on it
(records-actors-dialogue.md). The opt-in class passed 6 of 6; the commit was built and tested by the Bethesda session in
its own build clone (at `15f240509` with the Shared pin `883b8248` and its eight packages applied together; build.ps1
-Full -AnalyzerProfile Development, both targets, 0 errors; the default suite 42,316 tests, 32,588 passed, 0 failed,
9,728 skipped), not by the integrator; the Full analyzer profile was not run.
