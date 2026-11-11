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
