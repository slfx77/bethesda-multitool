# Van Buren (the cancelled Fallout 3, 2003-12-9 PC prototype)

Written 2026-11-29 (VB-OPEN). New notes for this area go here, not into CLAUDE.md. The build is staged at
`Sample/Builds/Van Buren (2003-12-9, PC - Prototype)/` and resolves in tests through
`RealAssetPaths.Classics.VanBuren()`.
⛔ CLEAN ROOM: `kran27/VanBurenTools` is GPL; never open or consult it or any other Van Buren tool's source. Every
format here was derived from the data by exact tiling; F3.exe's own code is the behaviour oracle where a reader cites
it (`VanBurenMapFile`).

## Detection

- `BethesdaGame.VanBuren`, appended after `FalloutBrotherhoodOfSteel`. Markers (all three, existence only):
  `resource.rht`, `English.stf`, `data\_CRT.grp`. F3.exe (MZ, 3,194,880 bytes) is no marker: a copy of the data
  without the program is still the install; its `GameLayouts` row (`F3.exe`, root `""`) gives platform PC.
- ⚠ No `.grp` is mounted and none is a declared artifact: `data\_CRT.grp` is in `ClassicMarkerOnlyFiles` and the
  profile has no archive globs. A glob, or `_CRT.grp` as an ordinary marker, makes `FileTypeDetector` call a `.grp`
  classic data, and Explore then plans the install folder instead of the archive: `data\Maps.grp` loses the route to
  its `.EMAP` Map Viewer card. A mount would also stack every archive's `NNNNN.TAG` names in one folder.
- What opens the install: the folder, F3.exe, English.stf, resource.rht (Explore plans a Folder rooted at the
  install; `stats`, `list`, `show` load it). What stays an archive: every `data\*.grp`.
- The tree: `English.stf` 254,846 bytes, `resource.rht` 346,410, `data\` 24 `.grp` holding 7,044 entries (six are
  12-byte empty archives), plus a second `Sounds.grp` under `data\Demo\data\`.

## The .grp container

Little-endian: 2, 1, the entry count, then `(offset, size)` pairs; payloads tile from `12 + 8 * count` to EOF, 24/24
archives. No magic: the probe is the full tiling walk, run LAST of the real formats; its step in the probe chain and
the wording a damaged one gets are in `archives-and-disc-images.md`. ⚠ Entries carry NO name: `resource.rht` names
every one by `(group, index)`, 7,044 of 7,044; the listing name `NNNNN.<TAG>` is mechanical.

## EEN2 entity templates (`VanBurenEntityTemplate`)

- Layout: `EEN2`, u32 0, u32 = the offset of the `GENT` chunk, THREE u16-length ASCII strings, 5 bytes, then chunks
  `tag[4] + u32 version + u32 length` with the length counted FROM THE TAG (the 12-byte header included), tiling to
  the record's last byte. 285 of 285 walk; the first chunk is `EEOV` on all 285; each holds exactly one `GENT`, 44
  bytes, version 1; the +8 dword is its offset on 285 of 285.
- The eight groups and their chunk sequences: `_AMO` 20 `EEOV GENT GITM GIAM`, `_ARM` 22 `... GITM GIAR`, `_CON` 48
  `... GOBJ GCON`, `_CRT` 108 `EEOV GENT GCRE`, `_DOR` 13 `... GOBJ GDOR`, `_ITM` 5 `EEOV GENT GITM`, `_USE` 18
  `EEOV GENT GOBJ`, `_WEA` 51 `... GITM GIWP`. resource.rht types: 3500, 2500, 3600, 1400, 2600, 1800, 2700, 2400.
- Strings: the first is a MODEL, a mesh name resource.rht lists, on 282 (3 empty), only 176 distinct values; the
  second is empty or `*_INV.dds` (79); the third is empty except on 50 weapons (`*_ACT.dds`).
- The 5 bytes are `01` then a dword of 1 (272) or 0 (13: `_CRT` 12, `_DOR` 1). Not interpreted; neither are the
  chunk interiors.
- ⚠ Near misses, each failing all 285: TWO strings before the 5 bytes (what `VanBurenEntityRecord` reads), four
  bytes instead of five, a length of the body alone. ⚠ The lenient reader SCANS for tags, and the digits and capitals
  of a weapon's third string read as one (`223M` in `WP_223Minigun_ACT.dds`, 3 weapons): never build a chunk list
  from the scan.

## GENT string ids

- Dwords 0 to 3 of `GENT` are `English.stf` ids, ONE-BASED: id n is the directory's string n - 1, and 0 is none.
  Zero-based, `Ammo9mm` (ids 869, 870) is named with its own description and described as "A first aid kit.";
  `KitsFirst_Aid_Kit` becomes "Security Kit". Against the model string's words the one-based reading scores 59 of 107,
  zero-based 24, plus one 9.
- Non-zero per slot: 107 / 34 / 20 / 7; non-empty text 107 / 34 / 19 / 6 (id 285 is an empty string: Bobby's second
  pair). 0 ids past the table. Slots 2 and 3 are a second name and description by their prose (`GMC Soldier` /
  `Cpl. Armstrong`); which name the game shows when is not established. Dwords 4 to 7 are not interpreted.

## Identity of the records (`VanBurenRecordSource`)

- The NAME is the identity: resource.rht names all 285 templates (285 distinct), and the maps cite a template as
  `NAME.EXT` (EXT = the group stem without `_`): of the 226 length-prefixed `NAME.EXT` strings in the 37 `Maps.grp`
  EMAPs, 215 name a template of that group (the 11 others name templates the build does not ship). A scan, not the
  `EME2` walk.
- Record types `VAMO VARM VCON VCRT VDOR VITM VUSE VWEA` (one per group) and `VSTF` (strings). EditorID = the
  resource.rht name (`Weapons9mm_Autoloader`), never the model string. FormID = `Compose(0x63,
  ClassicNameHash.Of("NAME.EXT", 24))` for templates, `Compose(0x64, id)` for strings (BoS holds 0x60 to 0x62, Oblivion
  PSP starts at 0x6D). 0 collisions over the 285.
- A FormID collision THROWS, never renumbers: "resource.rht names two templates NAME.EXT." when the two keys are equal
  ignoring case (the hash folds case), else the widening message. An entry the index does not name keys on
  `_GRP\NNNNN.EEN2` (EditorID `_GRP_NNNNN_EEN2`); none on retail.
- Fields: Template, Group, Entry, EntryName, ResourceType, Chunks, Model, Texture, SecondTexture, and each non-zero
  id with its text (`NameId`/`Name` ... `SecondDescriptionId`/`SecondDescription`); an id the table holds empty shows
  an empty text. FullName = the name, else null (178 templates). `ModelPath` stays unset: the model is a mesh name
  inside a `.grp`, not a path.

## English.stf (`VanBurenStringTable`)

- 3, 1, the count, 16-byte records `(offset, length, file length, 0)`, strings tiling to EOF: 3,281 strings, 35
  empty. ⚠ WINDOWS-1252 (`EsmStringUtils.DecodeGameText`), not ASCII: 50 strings hold bytes above 0x7F, 0x96 (the en
  dash, U+2013) 52 times, 0x94 and 0xE0 once each (ids 653 and 296 among them); an ASCII read turns each into '?'.
  The template strings and EEN2 names hold no byte above 0x7F.
- Markup kept in the text: 1,606 strings open with a colour code (`{c16711680}` 1,025, `{c255}` 556, `{c13209}` 25;
  player-style replies and NPC-style lines by their prose, not used), `{i` 116, `{u` 31, `{b` 25, `<TOKEN>` 62.
- The 3,246 non-empty strings are `VSTF` records: EditorID `STF_<id:D4>`, fields Id, Length, Text (one line).

## No speakers

No file the records read ties a string to a speaker or a conversation, so the strings are a flat list (as BoS's
`BOST`) and the Dialogue tab has no tree. The links most likely sit in the compiled scripts of `Scripts.grp` (83 type
1200 scripts named per entity, with event handlers): a byte scan of the `Bobby` script finds 151 distinct 4-byte
aligned values naming a colour-coded string, with runs 287-294 and 296-302 where its conversation sits. A scan is
not a reader (7.47 colour-string hits per KB in meshes against 24.2 in scripts), so no line is attributed.

## Damaged inputs

A missing or malformed file degrades SILENTLY, as Battlespire's source does: a group archive that does not tile, or
an EEN2 record that does not walk, contributes no record; without English.stf the templates keep their ids and lose
their texts and there are no `VSTF` records; without resource.rht the templates keep their archive names. Only a
FormID collision throws.

## In the app

The records list under "Other Records" (stats: "Other"), one group per signature; the Actors tab says the game has no
actor table; the folder's Maps pane has no world adapter (Van Buren is the one classic profile without one: its
levels open from `data\Maps.grp` as an archive). Retail counts are pinned by `VanBurenRecordSourceRetailTests`
(opt-in), measured 2026-11-29 by read-only census scripts that share no code with BMT. Not yet looked at in the app.
