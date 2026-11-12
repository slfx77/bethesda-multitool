# TES Travels mobile games: Stormhold, Dawnstar, Oblivion mobile

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## Notes that opened the group "Archive commands"

```text
#   Dawnstar .lmp lumps: "-name-" + BE u32 offset + BE u16 length, the directory ending exactly
#   where the first payload begins and payloads tiling to EOF with no gaps.
```

## Notes that followed `sprite info` in the command list

```text
#   Stormhold .cus (--game stormhold|sh, auto-selected by extension): the mobile block's only custom
#     image format. BE int32 w, int32 h, u8 key flag, u16 key colour, u8 palette count, then a 0RGB
#     4:4:4 palette and one byte per pixel; 12 + 2N + w*h == file length on all 37 retail sprites.
#     ⚠ The transparent slot is the FIRST palette entry equal to the key colour and is NOT always
#     slot 0 (it is 4 in two files, 2 in one). ⚠ wardenheads4bit.cus is 8 bits per pixel like every
#     other .cus — the name describes its colour budget. Multi-pose art is one horizontal strip
#     whose frame count lives in the game's tables, not the file.
#   Stormhold/Dawnstar maps (Explore > Maps, TravelsWorldDocumentSource, `3113efb3`): geomin.dat IS the world (37 maps,
#     80/80 links reciprocal) placed by the engine's edge rule (javap: N = y < 0 = column 0; the 19 x 19 hub centered on
#     a 35-cell edge, +8; codes 1..4 carve 1 x 5 passages from cell 17). ⚠ Interiors are GENERATED (java.util.Random,
#     id x 5,000 Stormhold / x 8,000 Dawnstar): no file holds a cell, so 2D layout only. Dawnstar's names live in
#     i.class, not data.
```

## Notes that followed `classic map` in the command list

```text
# ⚑ A J2ME title IS its JAR: `stats <file>.jar` works on Stormhold/Dawnstar/Oblivion mobile because
#   ClassicGameLocator matches the install markers against the archive's ENTRY NAMES, and the
#   analyzer mounts a file source as an archive and a directory through the profile — so a JAR and
#   the directory it was unpacked into behave identically. Shadowkey's root is the Symbian
#   application directory (…\system\apps\6R51); an Oblivion PSP root is one extracted UMD tree,
#   or the UMD image itself since 2026-10-15 (the GR.ARC note above).
#   Travels record synthesis (measured 2026-09-05): Stormhold 440 (S* — classes, races, skills,
#   items, spells, monsters, sprite families, drops, dungeons, NPC strings), Dawnstar 482 (D*, the
#   SAME table readers over its .lmp lumps plus helptext), Oblivion mobile 616 (OMAP levels, OATL
#   atlases, OMSC scripts, OMTX lang strings), Shadowkey 9,365 (SZON zones, SENT placements, STRG
#   triggers, SSUR surfaces, SMSH meshes, SSPR sprites) and Oblivion PSP 87 (OPAK pack entries,
#   keyed by a NAME hash so a cross-build diff over the seven dated betas compares like with like).
```

## Oblivion mobile: the China builds

- **China 2007-9-20 and 2007-9-10 read** (`a3b6e358e`; javap listings Read, corpus Measured 2026-11-11). The third
  install marker is the text table each build's loader opens: lang_0.txt (2006-7-14), lang_0.dat (2007-9-20) or
  lang.dat (2007-9-10). Records: 616, 616, 655 (maps 17/17/18, atlases 21/21/31, scripts 32, text 546/546/574);
  2007-9-20 is the 2006 data set (32 scripts, 17 maps byte-identical) with Chinese tables and re-cut sheets. A .dat
  table: big-endian u16 count, then per record s16 id, u16 byte length, Java modified UTF-8 (not Encoding.UTF8).
  ⚠ lang_N.dat is looked up by STORED id, base table then overlay, as lang_N.txt; lang.dat by record POSITION,
  1-based: its stored ids 0..573 are never read and its engine discards LOADLANG's operands (one table, no overlay).
  2007-9-20: lang_8 id 366 and lang_10 id 365 differ from lang_0 and are never shown (the base table answers first).
  Every case 0 to 78 reads the same operands in the three interpreters (Read), so the opcode table's widths hold
  for all three (14 reads its second byte only when the first is 0 to 4; the decoder always reads two); tiling
  only confirms them. Opcode 79 exists only in the 2007-9-10 interpreter: a slot byte, then a value byte the
  engine reads only when the slot holds an actor (as 78). At its one use (end_16.scr byte 627) 0, 1 or 2 operand
  bytes tile; only 2 decodes no error opcode. Opcodes 5 and 65 are used once each there; 6 only as the
  label byte of l04_4b.scr's orphaned marker. Opcodes 5 and 6 read one byte and do nothing with it (Read, all three
  builds). The table is the union of the builds' interpreters. ⚠ A repeated atlas id keeps its FIRST definition
  (every build's loader appends, its lookup returns the first match); four 2007-9-10 atlases repeat one (l03_l3 63,
  l11_l11 111, l13_clrl 89, l14_l14 22). An atlas pair is a palette substitution (find RGB, replace RGB) that only
  the 2007-9-10 loader applies; BMT keeps the 66 pairs raw, so l01_1, l03_1, l04_1, l06_1 and l14_1 draw 997
  common_walls.png tiles in the sheet's stored colors (each such level's detail counts them; l01_r shares the paired
  atlas and places none). 11 actor atlases carry pairs; the pairs recolor 10 (oh_emperor's one pair matches no
  palette entry). OPEN: what 65 and 79 change on the actor. Bucket B: OblivionMobileChinaRecordSourceRetailTests,
  OblivionMobileChinaScriptRetailTests, OblivionMobileChinaWorldRetailTests.
