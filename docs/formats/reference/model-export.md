# Model export: export nif, mesh info and mesh convert

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## Notes that followed `export nif` in the command list

```text
export nif <path> -o <dir>                  # Export NIF model to GLB with the native GlbWriter (NifGlbExportDefaults;
                                            #   the viewer's compatibility preview too). Since 2026-10-24 (`4d088fd45`) only
                                            #   Model Tools > Viewer's Export GLB asks NifGlbNormalizedAdmission: an
                                            #   Oblivion-family (above 4.2.2.0 through 20.0.0.5) little-endian static scene
                                            #   goes through the normalized shared writer (SceneGltfBuilder; it passed the S4
                                            #   corpus and Khronos gate); a skinned scene, a converted big-endian source and
                                            #   every other family fall back to the native writer.
```

## Notes that followed `export npc` in the command list

```text
                                            #   (--dmp / --dmp-equip work here too)
```

## Notes that followed `mesh info` in the command list

```text
mesh info <model> | mesh convert <model> <out>  # The shared model workflow (ModelDocument -> GLB or Blender package;
                                            #   `mesh formats` lists the readers, -e names an archive entry). Cut-2 NIF keys,
                                            #   each EXACT (version/user/BS/endian) and decoded strictly from nif.xml: K4 Skyrim LE
                                            #   20.2.0.7/12/83, K5 Skyrim SE /100, K6 Fallout 4 /130, K7 Fallout 76 /155, K8
                                            #   Morrowind NetImmerse 4.0.0.2, K9 Oblivion Gamebryo 10.x (ten keys: 10.0.1.0/0/0,
                                            #   10.0.1.2/0 BS 1 and 3, 10.1.0.101/10/4, 10.1.0.106/10/5, 10.2.0.0/10 BS 6, 7, 8,
                                            #   9 and 11), K10 Starfield 20.2.0.7/12 BS 172, 173 and 175. Engine rules are
                                            #   Assumed unless an RE doc reads them (Skyrim LE:
                                            #   docs/formats/skyrim-tesv-shader-semantics-20261012.md; Morrowind:
                                            #   docs/formats/morrowind-fixed-function-20261028.md); each game's
                                            #   board lists its open engine questions. ⚠ BS 131 and later store a uint Unknown Int
                                            #   where Process Script was (a four-string header walk misreads every Fallout 76
                                            #   file), and a BS 155 shader stores its data ONLY when its Name holds no string
                                            #   (nif.xml '!$Name'; every non-empty retail Name is a .bgsm/.bgem path, so that file
                                            #   is the only source). ⚠ 4.0.0.2 has no block-type table and no Block Size array:
                                            #   a block's size is what its nif.xml fields consume, walked from the inline type
                                            #   names; bool is 32-bit (Has fields hold pointer-like values). ⚠ 10.x (K9) has
                                            #   a type table but NO Block Size array either: the decoder measures each block
                                            #   from its nif.xml fields; below 10.2.0.0 a 4-byte word precedes every block (not
                                            #   in nif.xml; 0 in every readable retail file; recorded, never interpreted);
                                            #   10.0.1.0 has no BSStreamHeader; NiSkinData links the NiSkinPartition until
                                            #   10.1.0.0, NiSkinInstance from 10.1.0.101. ⚠ Starfield (K10) geometry is an
                                            #   EXTERNAL .mesh named by BSGeometry's LOD slot 0 ('/' read as '\', 'geometries\'
                                            #   and '.mesh' added; the lone .mesh reader decodes it); BS 170+ headers store
                                            #   Unknown Data bytes where Max Filepath was; BS 174's BSWeakReferenceNode holds 8
                                            #   bytes nif.xml does not describe (other version); materials are CE2 layered
                                            #   materials in the .cdb (no .mat file ships): one neutral placeholder per shader
                                            #   Name; skins bind by name outside the file and stay unbound.
```

## Lit classic exports (`1ff9b2dd2`)

`scene convert` and, for a Shadowkey zone, `mesh convert` take `--light game` (default) or `none`; a bare `--light`,
also before another option, is a usage error, exit 2. `classic level export`, `classic mesh export` and other formats
stay unlit; without app option `bmt.light` (inspection, Assets, world views), no change. Readers lower: Shared's writers
silently write a palette light program in its default palette. Arena: one-level interiors at Static, D1 look (a), in an
ordinary interior the unlit colors, no torch; exteriors, chunks, multi-level maps raw. Battlespire: the level's own
LEVELS.TXT line; Redguard: the plan world. The light row is the first diagnostic (none for Shadowkey on `game`), not in
the file: docs/formats/classic-export-light-20261111.md. Qualified by the foundation (2026-11-11): focused cases
(SceneConvertLightOptionTests, ClassicExportLightTests, ArenaExportLightTests, Bs6SceneModelReaderLightOptionTests,
RedguardSceneModelReaderLightOptionTests, ShadowkeyZoneModelReaderLightOptionTests), 8 original-data cases, two
Battlespire L1 GLBs passing pinned Khronos validation; L1 is Degraded (11,142 triangles exact, 12,585 unbounded), its
Blender export refused for size pending a Shared follow-up; not yet checked in the GUI.
