# Xbox 360 ESM: field endianness measured per game

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## From Xbox 360 ESM Conversion

⚑ Since 2026-10-22 the decode-time overlay is GAME-SCOPED (`SubrecordSchemaRegistry.GetFixedLeLayout(game, ...)`,
which the records view's `SchemaRecordDecoder` asks for every big-endian subrecord): Fallout 3 and New Vegas read
these registrations (measured against both PC twins: no field they mark reads big-endian), Skyrim reads only
`SkyrimFixedLeFields` (ADDN DNAM +2 Flags 89/89, BPTD BPND +68/+72 impact data sets 12/12, WEAP DNAM +12 Flags
1,377/1,377), every other game none; a record with no game (`BethesdaGame.Unknown`) takes New Vegas's overlay
(Assumed: every production decoder passes the record's game, and a crash dump is pinned to New Vegas). ⛔ On Skyrim
the New Vegas offsets read WEAP DNAM's On Hit (+36) and CRDT's Effect (+12) little-endian and byte-swapped the weapon
Flags. Skyrim's other little-endian CANDIDATES (the RE census lists ARMA DNAM, BODT, VMAD, ...) are unmeasured (Open)
and wait for the Skyrim converter.

Alternate textures (MODS, MO2S..MO5S, DMDS) on all three Xbox 360 masters: the COUNT follows the record (big-endian)
and every entry field (name length, TXST FormID, 3D index) stays LITTLE-endian. Only that reading tiles: Skyrim
2,492/2,492, New Vegas 532/532, Fallout 3 328/328 subrecords (all big-endian or all little-endian: 0). Fallout 3 and
New Vegas store many lists REVERSED against PC (140 and 300; Skyrim none); `AlternateTextureParser` keeps the stored
order, the converter swaps only the count. The harvest (records view, world view) went from 0 to 1,651 / 322 / 149
base records.

The New Vegas PS3 master (big-endian too) follows the same rule for the ARMO and ARMA biped lists: the count big-endian,
every entry field little-endian, and that reading tiles every list, none malformed (measured 2026-11-16;
FalloutArmorAlternateTextureRetailTests.ArmorListCensus, `cb7c95e9c`).
