# Morrowind fixed-function render state, texture names, collision nodes and text keys (MW-K8, 2026-10-28)

How Morrowind.exe (the Steam 2026-6-15 build, plain x86 PE without symbols, SHA-256
eac72e1b3524ee0012d080d3c2e2e00e401464e41ee54f9afd6aaaadf2c221f5, image base 0x400000) draws a NetImmerse 4.0.0.2 NIF:
its depth state, vertex colors and specular, how it finds a texture a NIF names, what it does with RootCollisionNode and
AvoidNode, and how it reads NiTextKeyExtraData notes, with what BMT does. Every address is a VA in that image. Data: the
three archives beside it (Morrowind.bsa, Tribunal.bsa, Bloodmoon.bsa; 7,320 .nif entries, no loose Meshes or Textures).

Evidence: an investigator's read (REA over Ghidra, capstone), an independent verifier's read with unicorn runs of the
game's own code (only its CONFIRMED claims are facts here; its PARTIAL claims' confirmed parts are stated approximations),
the designer's checks, the design review's capstone reads and the stager's re-reads (each labeled). Labels: Read,
Emulated, Measured, Inferred, Assumed, Open.

## 1. Depth (NiZBufferProperty)

- SetState 0x6b82a0 writes ZWRITEENABLE (state 0xE) = Flags bit 1 and ZFUNC (0x17) = Flags bit 0 ? the renderer's map
  of the property's function : 8 (ALWAYS). ZENABLE (7) is never written from a property: its 8 write sites are the
  renderer-wide 0x6b8476, init 0x6b8919 and game code. Read and emulated over 32 flag and function cases (CONFIRMED).

  | Flags | ZWRITEENABLE | ZFUNC |
  |---|---|---|
  | 0 | 0 | ALWAYS |
  | 1 | 0 | the function |
  | 2 | 1 | ALWAYS |
  | 3 | 1 | the function |

- The function: the map 0x6b7d70 sends NetImmerse 0..7 to D3DCMP 8, 2, 3, 4, 5, 6, 7, 1; the creator 0x6e76c0 sets
  Flags 0 and TestFunc 3, and the 4.0.0.2 loader 0x6e7270 -> 0x6e9610 reads the flags only, so a NIF's property
  compares LESSEQUAL (PARTIAL K8-1b, its confirmed part; it changes no draw, only a label).
- No property: the NiPropertyState default is Flags 0 (ALWAYS, no write), but the game attaches its own
  "worldObjectRoot zBufferProperty" (Flags 3, TestFunc 3) to WorldObjectRoot and WorldProjectileRoot (0x417880, at
  0x4180be..0x41820c; the designer's read, not verified: Inferred), so a placed reference without one tests and writes,
  LESSEQUAL. Open: where cell references attach.
- Retail: Flags 1 on 1,069 real blocks and 3 on 307 (none with test off). The historical stager scan counted 1,070
  Flags-1 markers (1,377 markers overall), including a false embedded marker in Morrowind.bsa's
  `meshes/bloodsplat3.nif`; following a marker with another type name did not establish block ownership.
- Measured October29: that 17,836-byte entry has SHA-256
  `56b10b4b7c9116ea2bd377110f25add7af9fff2982c939c1c073504d8bd461dd`. Its block21
  NiParticleSystemController starts at0x1FAC. The stored Num Particles=168 at0x2035 and Num Valid=1 at0x2037,
  together with nif.xml's 40-byte NiParticleInfo layout, place the particle array at[0x2039,0x3A79).
  The 13-byte modifier/collider/flag trailer ends at0x3A86, exactly where block22 NiParticleRotation's type header
  starts. The apparent NiZBufferProperty header at0x244B lies inside capacity record26 [0x2449,0x2471);
  its apparent Flags=1 at0x246C crosses that record's Last Update and Spawn Generation fields. It is serialized
  particle payload, not a missing property. The retail census asserts these boundaries during its existing entry
  visit; the parser and the historical raw-scan evidence are unchanged.

## 2. Vertex colors (NiVertexColorProperty)

- The creator 0x6e6400 and the static default 0x6e62a0 set Vertex Mode 0 and Lighting Mode 1; SetDefaults 0x6fe380
  installs the default in state slot +0x1c; the loader 0x6e65c0 reads flags, then Vertex Mode, then Lighting Mode; the
  caller 0x6ad1ef..0x6ad204 passes the slot to the apply 0x6bb200, so "Vertex Mode 0, Lighting Mode 1" and "no property"
  are one path (CONFIRMED).
- The apply from a fresh state (emulated, the confirmed rows of the PARTIAL K8-2b):

  | Vertex Mode | Lighting Mode | D3D state |
  |---|---|---|
  | 0 | 1 | EMISSIVE, AMBIENT, DIFFUSE from the material; lighting on |
  | 1 | 1 | EMISSIVE from the vertex color; lighting on |
  | 2 | 1 | AMBIENT and DIFFUSE from the vertex color; lighting on |
  | 1 | 0 | lighting off (the vertex color shows unlit) |
  | 0 or 2 | 0 | lighting on with the light state cleared; ambient and diffuse sources kept from the previous draw |

  An APPLY_REPLACE texturing property with a base texture turns lighting off before the table (no retail block). That
  Direct3D 8 takes the lit alpha from the diffuse source and the unlit alpha from the vertex color is Inferred from its
  fixed-function definition.
- No property: the game attaches "worldRoot vertexColorProperty" (Vertex Mode 2, Lighting Mode 1) to its world root
  (0x417880: 0x418740..0x418811; the designer's read, confirmed by the design review in capstone, not verified:
  Inferred), so a placed reference without its own property draws its vertex colors as ambient and diffuse, lit.
- Retail: 554 blocks, (0, 1) x 553 and (1, 0) x 1; 41,707 NiTriShapeData blocks, 21,860 with vertex colors; 48 NIFs hold
  both vertex colors and a property (the Vivec banners ex_v_ban_*_01, in_akulakhan00, terrain_rock_ma_*).

## 3. Specular

- SetState reads specular only through 0x6fe510 (`mov eax, [0x7de3d8]`), the static default NiSpecularProperty, built
  with Flags 0 by 0x6df640 and written only at NetImmerse init and shutdown. A Flags-1 NiSpecularProperty in the state's
  specular slot (+0x2c) still gives SPECULARENABLE 0 (emulated); no compare of a material specular color exists. So no
  NIF draws a highlight (the confirmed rule of the PARTIAL K8-3; its two wrong supporting facts are not used).
- Retail: 8 NiSpecularProperty blocks (Flags 1); 6,999 of the 19,416 NiMaterialProperty blocks store a nonzero specular
  color. Neither reaches the device.

## 4. Texture names and archives

- The NIF path: NiSourceTexture's loader 0x6dedd0 hands the name to TES3Stream 0x51ad90, which replaces its directory
  with "Textures", calls ResolveFile 0x47a960, and on a miss retries the name as stored. ResolveFile: a name whose
  character at length - 4 is '.' and whose last three characters are "tga" or "bmp" (_stricmp, ASCII folded) is tried
  with 'd', 'd', 's' first, then restored and retried; the archives, then "Data Files\" + name, then the name relative to
  the working directory (the verifier's read, the confirmed part of the PARTIAL K8-4a).
- Archives: Data Files\Morrowind.bsa, then [Archives] "Archive 0", "Archive 1" ... until a miss (0x47a600), each
  inserted at the list head (0x4934d0); a lookup (0x4936a0) starts at the archive of the last hit, wraps, and a miss
  resets the start to the head (CONFIRMED). The archive hash 0x494380 folds ASCII case and not '/' (13,809 of 13,809
  stored hashes reproduced, CONFIRMED). An archive entry whose loose copy is newer is invalidated (0x493dd0).
- Census (the verifier's resolver model, CONFIRMED, reproduced by the stager): 4,420 names, 22,021 references; 4,367
  names (21,928 references) resolve and 53 (93) do not, every hit a .dds; 3,668 names (18,527 references) resolve only
  through the .dds spelling. Near misses: as stored only 699 names; any extension swapped (BMT's former rule) 45
  unresolved names (85 references); the archive registration order moves 62 names. The .dds-first order cannot be told
  from stored-first on retail (no .tga or .bmp ships).
- 62 names live in more than one archive and 53 of them differ in bytes, so which pixels the game shows for those depends
  on its lookup history (Open). With the fresh-start order (Bloodmoon, Tribunal, Morrowind) the hits split 3,481 / 463 /
  423 (Morrowind, Tribunal, Bloodmoon); BMT's file-name order (Bloodmoon, Morrowind, Tribunal) gives 3,527 / 417 / 423.

## 5. RootCollisionNode and AvoidNode

- The attach caller 0x4f1670 calls SetAppCulled(1) unconditionally on the collision root the object search 0x4f14d0
  stored (the first child that IsKindOf RootCollisionNode) at 0x4f16bd..0x4f16cc, so a reference's collision root is
  hidden at attach, the 16 of the 3,399 retail RootCollisionNodes whose own Flags leave them visible included (the
  confirmed part of the PARTIAL K8-5d; Flags bit 0 already hides the other 3,383). RootCollisionNode overrides AttachChild (slot 37, 0x6a2b90), which NIF linking does not use (it places children
  through slot 40).
- No code specifically culls by the AvoidNode type: the nine references to its RTTI are pick filters, its RTTI and
  ContainsAvoidNode (CONFIRMED K8-5c); it equals NiNode in vtable slots 9 to 41. That its shapes draw outside an excluded
  ancestor branch is Inferred; AvoidNode does not override inherited RootCollisionNode exclusion. Retail: 7 AvoidNodes,
  in in_lava_1024_01, in_lava_256a, in_lava_oval, in_lava_256, in_lava_512, in_lava_1024 and act_hot_oil_512.
  The measured in_lava_1024 graph places AvoidNode26 beneath RootCollisionNode25: its shape27 is excluded along with
  that collision root's direct hull29.

## 6. Text keys (NiTextKeyExtraData)

- Tables: 150 group names at 0x78a970 (ending exactly at 0x78abc8), a kind per group at 0x78b0a8 (kind 1 x 112, 0 x 22,
  2 x 6, 7 x 4, 3 x 3, 4, 5 and 6 one each; every Idle* group kind 1), a key-name table at 0x78abc8, 8 kinds wide and 39
  rows deep, name = table[kind + 8 key] (CONFIRMED K8-6a; the 39 rows tile to 0x78b0a8, the designer's D-3), and one key
  list per group at 0x78b300 (39 u32 each, -1 terminated, ending exactly at 0x790e68; the design review's and the stager's
  read, not in the verifier's verdict). 145 lists equal the kind's names; SpellCast and HandToHand lack Equip Attach and
  Unequip Detach, Crossbow and ThrowWeapon lack Shoot Attach, BowAndArrow lacks Shoot Follow Attach.
- The parser 0x4c30f0 (called from 0x4edc8a): a key's label is split into notes at LF (a leading CR skipped to the first
  LF); a note beginning "Sound:" or "SoundGen:" (folded) is a sound note, ignored before any group key, else its id is
  cut after "Sound: " or "SoundGen: " at the first ',' or ' ', and a SoundGen name must be one of Left, Right, SwimLeft,
  SwimRight, Moan, Roar, Scream, Land; any other note takes the first group whose "%s:" is a folded prefix and then the
  first key of that group's list whose "%s: %s" is a folded prefix; anything else is 'Bad note string'. A group key
  stores ROUND(float32(time x 15)) in the group's slot for the key: the product is stored to a float before its fistp
  (Read, 0x4c34a6..0x4c34b2: fld, fmul by 15.0f, fstp to a float, fld, fistp; the bad-note frames take the same float
  store at 0x4c35a2, 0x4c35f9 and 0x4c3761; the review's capstone read, not in the verifier's verdict), so 0.3 s is
  frame 4 and 1/30 s frame 0, where the double product gives 5 and 1 (14 of the 10,667 retail keys differ between the
  two rules; no note verdict, count or order warning changes). A kind-1 Start or Stop also fills Loop Start or Loop Stop
  while they are 0. After the block, kind 1 warns "Loop Stop frame is before Loop Start frame", kinds 0 and 1 "Stop
  frame is before Start frame"; other kinds are not checked (the stager's capstone read of 0x4c39c2..0x4c3a5a).
- Retail .nif entries (the stager's mirror of BMT's parser): 351 blocks in 343 files, 10,667 keys, 12,807 notes: 8,246
  group keys, 3,645 SoundGen, 246 Sound, 2 ignored sound notes, 668 bad notes, all "Talk: Start/Stop" and "Blink:
  Start/Stop" of head models, no order warning. Which models the game hands this parser is not traced; the head notes
  suggest another path reads them (Inferred).
- Open: which group a placed reference plays, its window and its start phase (K8-6b).

## 7. What BMT does

- ModelDocument (`mesh info|convert`, GLB and Blender export): an NiZBufferProperty gives depth test on, write = bit 1,
  compare LessEqual or Always by bit 0; no specular (factor 0 with the color kept, an NiSpecularProperty typed with
  specularEnabled false); an NiVertexColorProperty's pair routes as in section 2, and a shape without one declares the
  world root's (2, 1); a .tga or .bmp name is looked up by its .dds spelling first, then as stored, other names as
  stored; every NiTextKeyExtraData becomes a `bmt.nif.tes3-text-keys` native row with every note's verdict and frame
  (split into parts, each with part, partCount and firstNote, when its notes pass 1,024 or the row's character budget;
  77 retail blocks hold more than 64 notes, the largest 841), with Information diagnostics for order warnings and bad
  notes. RootCollisionNode geometry stays Collision-purpose.
- The legacy renderer (World tab maps, Model Tools, Explore > Assets, `render`): (0, 1) draws without vertex colors,
  (1, 0) draws them unlit; an NiZBufferProperty's write bit and Flags 0 reach the transparency stream; no shape enters the
  specular branch; AvoidNode shapes outside collision subtrees can draw; every shape beneath a RootCollisionNode stays
  out, including shapes reached through an AvoidNode. The decoded mesh cache version is bumped.
- The native `export nif` writer (NifExportExtractor): it walks the scene through the same NifSceneGraphWalker, so an
  AvoidNode is a node there too, but its shapes remain excluded when a RootCollisionNode is an ancestor. Shapes outside
  collision subtrees can be exported. ModelDocument separately retains collision-purpose geometry. The native writer
  builds its own submeshes, so none of the depth, vertex-color or specular rules (sections 1 to 3) reaches them, and its
  material output is otherwise unchanged.
- Not changed: the legacy texture resolvers keep their stored-first, any-extension rule (8 references to the *.nif-named
  textures draw where the game finds none) and the archives keep their file-name order; the opaque pass writes depth for
  a write-off property on an opaque shape (a scope choice); the native `export nif` writer's materials.

## 8. Stated approximations and Open items

- The no-property draws (sections 1 and 2) rest on the designer's read of 0x417880, not verified.
- The vertex-color rows, the specular rule and the .dds-first order rest on PARTIAL verdicts' confirmed parts.
- Vertex Mode 1 with Lighting Mode 1, Vertex Mode 0 or 2 with Lighting Mode 0, and APPLY_REPLACE with a base texture
  keep BMT's draw (no retail block).
- Texture names: the directory replacement, the stored-name fallback and the working-directory probe are not modeled (no
  retail name moves); what the engine draws for an unresolved texture is not read.
- Text keys: ROUND of the float32 product as half to even, the float store as round to nearest (the x87 control word
  Assumed); the sound and SoundGen run-time lookups and the shared
  open-group list are not modeled; .kf streams are not read (the model reader declines them).
- The Xbox builds take the PC executable's rules (Assumed; their executables are unread).
- Open: the emissive-only light state of 0x6bb6c0 (K8-2c); the archive lookup history behind the 53 byte-different
  duplicate names; the passive-decor clip (K8-6b); callers of RootCollisionNode::AttachChild and the NC/MRK extra data;
  the AvoidNode shapes' look over the lava.
