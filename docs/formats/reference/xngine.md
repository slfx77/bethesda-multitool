# XnGine shared rules (Daggerfall, Battlespire, Redguard)

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## Notes that followed `classic mesh` in the command list

```text
classic mesh info <archive|.3D|dir> [-e X] # Mesh archive summary, or one mesh's
                                           #   points/planes/triangles/textures/polygon census

classic mesh export <archive|.3D|dir> -e X -o <dir>  # One mesh -> GLB (half turn to glTF Y-up;
#   one primitive per texture). Daggerfall ARCH3D.BSA: -e is an OBJECT ID; textured when ARENA2's
#   TEXTURE.nnn + ART_PAL.COL sit beside the archive. Retail: 10,251 records (10,109 v2.7 / 134
#   v2.6 / 8 v2.5), 10 ids repeat.
#   ⚑⚑ CHIRALITY IS READ FROM ALL THREE ENGINES (RE-26 FALL.EXE, RE-27 GAME.EXE, RG-C1 RG.EXE, 2026-10-06;
#   docs/formats/xngine-display-chirality-20261006.md): each displays its native frame (+X right, +Y DOWN,
#   +Z into the screen) RIGHT-HANDED. ⛔ So the old Y flip alone, (X, -Y, Z) with each triangle's corners
#   swapped, wrote every Daggerfall, Battlespire and Redguard mesh as the MIRROR IMAGE of the game's, and
#   so did the cut-1c reader. Since 2026-10-06 one rule serves every XnGine game, in the reader and in this
#   export: the half turn about X, (X, -Y, -Z), normals likewise, faces in STORED corner order, no swap.
#   ⛔ A symmetric fixture, the outward-winding check, Battlespire's 7volc ring and per-object fits cannot
#   see chirality; a chiral synthetic through the writers and Hop F's legible text can.
```
