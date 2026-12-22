# Oblivion PSP

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## Notes that opened the group "Archive commands"

```text
#   Oblivion PSP GR.ARC: an OPTIONAL "A2.0" tag (the Jun 2006 beta has none), u32 count/dataStart/
#   nameTableOffset/nameTableSize, 16-byte records, 32-byte-aligned payloads, a NUL-terminated name
#   table ending exactly at EOF. ⚠ The untagged Jun 2006 revision stores payload offsets RELATIVE
#   to the data area; alignment is applied in RECORD space and the base added afterwards.
#   ⚑ An Oblivion PSP UMD image (.iso, or the DVD-shaped .chd under ../Media/<build>/) IS its build's install since
#     2026-10-15 (`4b735048`): `stats`/`list`/`show`, Explore and the world adapter read GR.ARC INSIDE the image
#     through `IArchiveBackend.OpenRead` (DiscImageBackend: a window over the file's sectors, DiscImageFileStream,
#     when the image has no raw sectors; anything else is extracted whole), never extracting the pack (up to 216 MB);
#     records and catalogs equal the extracted tree's on all six builds, Rhalta_2's map and model on 2007-1-31
#     (OblivionPspDiscRetailTests). ⚠ The catalog root is labeled by the image's file name (iND-TESTO310107.chd):
#     the image carries no build name.
#   ⚑⚑ Oblivion PSP TEXTURENATIVE pixels are SWIZZLED (`RwPspTexture`, `2380fdfe`; read in all six EBOOTs + verified):
#     bit 0 of the u32 at +0x60 (1 on all 19,801 retail rasters) = every level is stored in 16-byte x 8-row GE blocks
#     at its OWN row pitch P: byte (row y, column x) at ((y>>3)*(P>>4) + (x>>4))*128 + (y&7)*16 + (x&15). P == 16
#     is row order at any height; P > 16 with h % 8 != 0 is refused (none in retail). Name = 32 B at +0x6C, mask
#     name = 32 B at +0x8C (all zero on retail), +0x68 = the loader's filter/addressing word (kept raw). ⛔ BMT read
#     rows linearly until then and its pixel pins held scrambled images: palette/alpha/count checks are blind to
#     ARRANGEMENT; the control is the 2007-1-31 LegalScreen, legible only unswizzled. RWS effect-stream image
#     dictionaries (0x0023 / 0x0018) are LINEAR.
#   ⚑⚑ Oblivion PSP WORLDS in Explore > Maps (`e7b3d4bc`, phase 1; census + verifier TestOutput/oblivion-psp-world-census*):
#     a zone = a pack entry whose 0x071C registry declares a CZone (2/61/71/72/72/3 = 281); its CZone attaches ONE
#     rwID_WORLD (plain RW 3.7 BSP, no native data). ⚠⚠ The 0x0716 +4 word is a NAME string length (not a version word);
#     payload bounded by the u32 at headerLength + 4, then 0..3 'X'. 0x0704 entities: lead 0 or 0xFFFFFFFF, class then
#     GUID packet, 8-byte zero terminator; CSystemCommands 0 = attach GUID, 1 = RwMatrix (rows right, up, at, pos; ROW
#     vectors), collected across both system sections. Frame AS STORED: right-handed, +Y up, CCW fronts, v = 0 top
#     (legible sign text; never mirror). Textures bind by name, ASCII a..z FOLDED, as the game's find does (TEXTURE
#     BINDING block below; June 2006 binds in G, its loose NAME.txd, as on a fresh entry). RwWorldReader strict (tiling,
#     counts, BINMESH strips == list); OblivionPspWorld* adapter (map from above, markers, scene at spawner "1").
#     Assets maps a file to its zone through the leaf's LAYER SOURCE (assets preview rework B2): a build tree mounts GR.ARC
#     at the tree root, so a member's path has no pack segment (OblivionPspWorldDocumentSource.EntryForLayeredAsset). That
#     mapping names every member, zone or not, so it is the one adapter that is NOT exact: Open in Map Viewer waits for
#     the catalog. An image install shows GR.ARC as one leaf, so no zone has an Assets node there.
#     ⚑ `scene info|convert` reads a zone (`69a7c34a2`; OblivionPspZoneSceneModelReader, bmt.oblivionpsp.world)
#     from GR.ARC (by content), the extracted build folder (with --entry or --all) or the UMD image (--entry or --all):
#     OblivionPspZoneSource lists the catalog's zones (281 of 690 entries; the probe is the catalog's own rule,
#     OblivionPspWorldCatalogBuilder.DeclaresZone, registry at most 65,524 bytes) and returns the 3D view's document
#     unchanged, so textures bind through the whole pack (an extracted entry is refused). The sky dome exports at the
#     origin with isSky (owner card pending). ⚠ The GLB writer lowers Additive to transmission + emission (unlit,
#     uniform vertex color) or the brightness-alpha BLEND fallback, not to BLEND plus multitoolMaterialPresentation (the
#     direct SceneGltfBuilder path only); a reopened GLB with a transmission primitive under a sky node is refused
#     natively (Shared request S-1). OblivionPspWorldInstall.Open also takes a GR.ARC file.
#     `scene info` on a zone decodes its bound textures and resolves the writer's fidelity under the memory gate
#     without writing (the reader declares no pixel-free inspection; BethesdaSceneWorkflow resolveFidelity). Exports
#     from the extracted tree and from the UMD image are byte-identical and pass the Khronos validator with no error:
#     Shared's affine lowering (pin a0aa6aec) clears the validator's NODE_MATRIX_NON_TRS errors on the non-TRS
#     placement matrices, and OblivionPspZoneSceneRetailTests.Validator_AcceptsConvertedOriginalZones asserts no
#     error on rhalta_7, Rhalta_2 and Hub_3 of 2007-1-31.
#     `mesh info|validate|fidelity|dump|package|convert` read a pack MEMBER's model (`bf6d96b30`;
#     OblivionPspClumpModelReader, bmt.oblivionpsp.clump) from GR.ARC, the extracted build folder (only with --entry)
#     or the UMD image, with --entry <member>/<NNNN>.clump|rws (the ebony arrow: Weapons/0039.clump of 2007-4-27);
#     `mesh convert <GR.ARC>` without --entry converts every member model (56 / 449 / 481 / 510 / 510 / 147 a build,
#     census M1T); the 1 / 6 / 2 / 2 / 2 / 3 emitter-only models (census M6) hold no mesh and the GLB writer skips
#     them ("No drawable geometry is selected.").
#     OblivionPspMemberSource serves a CLUMP resource's payload, or an RWS resource's FIRST CLUMP chunk
#     (no retail RWS holds two: census M6R), under its own media type, which the probe requires besides the 0x10
#     chunk header (no other mesh reader claims a member model's bytes: census M9). The reader decodes rasters while
#     it places the model, so for a member `mesh info|validate` resolve fidelity and `mesh dump` reads with the
#     Conversion purpose (the zone reader's form); `mesh census` does not cover members. A path is probed for a pack
#     once per call (a disc image is mounted once to look for PSP_GAME/USRDIR/GR.ARC); a member model takes no
#     companion source (its textures bind through the pack). A texture name the model's context misses names the
#     other members holding it from an index built on the first such name by reading every RenderWare member once
#     (13 to 216 MB a pack); loose NAME.txd members are not in that index. An Oblivion PSP image or pack that cannot
#     be opened is treated as no pack: with --entry the user gets the archive refusal, not the reason.
#     ⚑ Explore > Assets lists the same models as files, Models\<member>\<name>.dff|rws, from GR.ARC, the build folder
#     and the UMD image (OblivionPspModelFileSystem, a layer behind the source's own files; only where the caller lets
#     the open look into files). The path is display text: GameFileEntry.ModelAddress holds the address above, which the
#     preview, the tile and the export use. The bytes are the WHOLE payload: an .rws is the authored stream, not its
#     first CLUMP. A third to a half of the models have only a GUID for a name; they are named after the entity that
#     shows them, its class, or the member. The list comes from OblivionPspMemberOutline: the member catalog over a
#     buffer in which only chunk headers, the registry, the entities and the resource headers were read, the rest zero
#     (0 to 6 MB of 10 to 205 MB from a CHD). ⚠ Decode nothing from an outline. The preview
#     (OblivionPspModelPreview) is the mesh document turned (x, -z, y), its linear vertex colors turned back to the
#     stored bytes, unlit; it never builds the holder index (searchElsewhere false), so a missing texture is named
#     without the members that hold it.
#     ⚑ `815afdca7` (docs/formats/oblivion-psp-zone-instances-20261028.md): the 2D map's default picture is the
#     TOP VIEW of the 3D scene (OblivionPspTopView over WorldTopDown, lazily tiled; 64 px a unit halved while the finest
#     level passes 8,192^2 samples: 2007-1-31 40 zones at 64, 28 at 32, 4 at 16), scene.editor and scene.ceilings
#     hidden, both sides of CULLNONE atomics; the stored-color picture (oblivion-psp.surface) is the second layer of the
#     same exclusive group. The scene is the world and sky domes (instance 0, key oblivion-psp/zone/<key>/world,
#     GeometryElement) plus one instance per drawn placement, id = its marker's Element(ordinal), transform E, key
#     .../entity/<ordinal> when any drawn geometry carries 0x20, else the shared .../model/<GUID N>[/hidden][/ceiling]
#     (2007-1-31: 1,520 instances, 495 keys); a 3D click and a 2D marker name one element with one placement block. The
#     bare zone key stays the whole-zone document (export). ⚠ Sky-dome MODELS held by CSceneObject placements are drawn
#     at E in 3D and put in scene.ceilings by NAME (a drawn material's texture holds "sky": 0 / 24 / 22 / 23 / 23 / 0;
#     owner call 7.2 (c), Inferred): the enclosure rule selects a strict subset (0 / 24 / 19 / 20 / 20 / 0, missing the
#     RhaltaOb_6/7/8 cloud layers) and the resource names are empty. ⚠ A scene load now reads the zone's geometry: a
#     changed entry fails the scene load; catalog thumbnails frame by the geometry-free LoadSceneFramingAsync
#     (IClassicWorldSceneFramingSource) and load the scene only on a cache miss. ⚠ Marker headings atan2(at.Z, at.X)
#     (4,605 of 4,659 in 2007-1-31) show only through a footprint or icon in Shared's map. Thumbnail recipe v3.
#   ⚑⚑ Oblivion PSP TEXTURE BINDING READ in all six builds (2026-10-26 and 2026-10-27; investigators + verifiers;
#     docs/formats/oblivion-psp-texture-binding-20261026.md): a material binds ONCE, at its stream read, through
#     RenderWare's DEFAULT find (2006-11-21 EBOOT 0x20B390, 2007-1-11 BOOT.BIN 0x218370; 2006-6-9, 2007-1-31 and
#     2007-2-1 run masked-identical copies, 2007-4-27 another compile of the same rule, emulated; nothing replaces it)
#     with NO current dictionary (handler A clears it after each dictionary, 0xAD578 / 0xB3B54): every LIVE dictionary
#     NEWEST FIRST (Create links at the head), ASCII a..z folded, first match; inside a dictionary the LAST stored
#     raster first (AddTexture inserts at the head), but in G the FIRST stored (ZoneTXD's move, 2006-6-9 0xC9A80,
#     emulated). Live at a zone world's read: the zone's own dictionary (stored before its world, 61/61 and 71/71,
#     72/72, 72/72, 3/3; 2006-6-9's zones hold none); still-referenced class and UI streams loaded after the boot
#     streams (which ones is Open; BMT does not search them, and in the four packs that leave a name unbound no world
#     result depends on them: D3, D4); the PERSISTENT streams loaded once at boot and never released (2006-11-21
#     GlobalStream, Heads, Weapons, Effects, Body, Quests, 0x141DC0; 2007-1-11, 2007-1-31 and 2007-2-1 twelve,
#     0x14D80C / 0x14DEA8 / 0x14DF24; 2007-4-27 GlobalStream, PlayerAnimations, JournalDependant, Heads, Weapons,
#     Effects, Biped, ThirdPerson, Quests, 0x1C7378; 2006-6-9 GlobalStream alone, 0x131860, flag +0x18 of its smaller
#     stream object; each loader run as game code, its gates admitting all; 2007-4-27's owner-destructor release sites
#     are unread, and no 2007-4-27 binding depends on its tail); G, the oldest, filled only by ZoneTXD ('%s-%s.txd'
#     (old, new) when a zone is current, the purge flag clear and the pack holds it, else '%s.txd'; only 2006-6-9 ships
#     .txd files). ⛔ Every other zone's own dictionaries are RELEASED AND PURGED before the next zone's stream loads
#     (0x85D40 / 0x8BE0C), so a name only another zone holds binds NULL and draws untextured, AS IN THE GAME (in
#     2006-6-9 the previous zone's ZoneTXD textures stay in G until the PostPurge after the next zone's load):
#     2006-11-21 binds 50 of its 1,483 cross-entry references (Body: GlenpointOb_1 30, Glenpoint_5 20) and leaves 1,433
#     untextured (GlenpointOb_2/3/4 are AnticlereOb_2/3/4's worlds byte for byte with EMPTY dictionaries; RhaltaOb_7's
#     RP_Chain); 2007-1-11 binds its 30 (Body); no world result of the other four builds changes. Near misses: any-entry
#     first match (1,483), previous zone still live, oldest first (Heads); own entry only binds 0. BMT
#     (OblivionPspTextureChain, OblivionPspPersistentStreamTable, all six rows): a pack whose DIRECTORY SHA-256
#     (header + records + names; OblivionPspArchive.DirectorySha256) names a read build searches own, then the
#     persistent dictionaries newest first, then G; a pack outside the table (none in the corpus) keeps own + loose and
#     reports the rest (texture-unresolved, a warning, plus "this build's persistent streams are not read"). In a
#     COMPLETE chain (recognized, every dictionary and raster name read, no own dictionary sharing a persistent resource
#     GUID; retail: every zone) a name no live dictionary holds is Information (texture-unbound), never a first match;
#     an incomplete one reports the miss as unresolved, warns a binding past the unread part (texture-binding-uncertain)
#     and the document once (persistent-streams-unread). ⚠ Unbound rests on D3, a measurement (no non-zone,
#     non-persistent stream holds an unbound name; OblivionPspWorldRetailTests.UnboundNames_NoClassOrUiStreamHoldsThem
#     pins it for 2006-11-21, 2007-1-11, 2007-1-31 and 2007-2-1; vacuous in 2006-6-9 and 2007-4-27): add a table row
#     only with it. ⚠ 2006-6-9's zones bind in G, which BMT searches as on a FRESH ENTRY (the loose NAME.txd alone:
#     ZoneTXD 0x9B234 loads '%s.txd' with no zone current or the purge flag set). On the retail zone-to-zone changes
#     (purge flag 0) the game loads '%s-%s.txd' (each shipped one is the destination's set minus the source's) in front
#     of the previous zone's G textures, which the PostPurge after the synchronous load prunes: every copy decodes as
#     BMT's (1,039 world references, 23 placed keys), only the binding identity differs (native row
#     textures/zonetxd-fresh-entry, binding Assumed: no read path is known to reach 1_2_Crypt's fresh entry, and a
#     CEnemyBehaviour.PrisonGuard still live after 1_1_Prison would recolor 8 of its 10 warrior references; Open:
#     template streams across a zone change). ⚠ Placed models bind the same way (2006-11-21 3 effect keys, Effects;
#     2007-1-11 CharTestSix's 37 armor keys, 2007-1-31 and 2007-2-1 its 31, BipedArmour, 'Hrud' = raster 39, the LAST
#     stored of two, and 1, Effects2; the other 8 cross-entry RWS keys of 2007-1-31 / 2007-2-1, held only by other
#     zones, draw untextured), Assumed that no class or UI stream loaded after the persistent ones holds the name
#     (native row textures/persistent-binding: 6 of the 31 tail names of 2007-1-31 / 2007-2-1, 32 keys, have
#     CEnemyBehaviourLoot copies that decode differently).
#   ⚑⚑ Oblivion PSP PLACED OBJECTS in each zone's model (2026-10-19; binding verifier
#     TestOutput/oblivion-psp-placed-objects-re-20261016-verify/VERDICT.txt section 5 and corrections C1..C7;
#     docs/formats/oblivion-psp-placed-objects-20261019.md): 13 drawn classes draw their FIRST rwID_CLUMP
#     attachment, else the first 0x10 CLUMP of their first rwID_RWS (0x29/0x2A group markers skipped, the 0x23 PI
#     dictionary NEVER bound); AreaTriggerBox, ZoneTrigger, CPatrolPoint, CZone are data, CSkyDome the sky path:
#     each dome (0 / 10 / 20 / 22 / 22 / 2 a build, 562 atomics, none lit) is a scene root at the identity carrying
#     Shared's camera-centered sky presentation (the sky path 0x62474 sets the clone's root to the camera's translation,
#     identity rotation, the entity's matrix discarded; depth writes off; drawn first), its atomics at Lc in the sky
#     path's order: the dome is a CLONE (RpClumpClone 0x1D7F0C), whose list is in STREAM order (the stream read adds
#     at the head, the clone re-adds at the head), so in-place atomics draw in stream order, deferred ones in reverse
#     (LIFO flush 0x158124); unlit, no fog, CSimpleAnimation not applied. ⛔ A clump read straight from a stream walks
#     in REVERSE stream order: only the clone restores it.
#     world = [v,1] x Lc x E: Lc stops BEFORE the clump root (its stored matrix is DISCARDED), E = command 1 with w
#     forced to (0,0,0,1), scale kept, never transposed. ⛔ Command 4 != 0 hides at load EXCEPT CDoor, CRotator,
#     CPathFollower (reader 0x4C518 ignores it); a CSceneObject command 0 of 0 hides; hidden placements (and any atomic
#     whose STORED flags lack rpATOMICRENDER 0x04: none in retail, all store 5) are in the default-off scene.editor set
#     (22/22/40 retail). 0xA06 {a, b}: b 0 in place (CULLNONE iff a > 0) unless 0xA03 or a material alpha < 255
#     defers; 1..0xFFFF deferred (depth writes off) through table entry b; bit 31 set = the default callback; 0xA07
#     index >= 0 = emitter, no mesh. ⛔ Table entry 0 sets NO blend (0x1586AC only draws; VERDICT 5.4's "inherited
#     SRCALPHA/INVSRCALPHA" is wrong): a table-0 item draws with the previously flushed item's blend, unknowable
#     statically (240 atomics in 2007-1-31). ⚑ Tables 2, 3 (and the unused 5) draw ADDITIVE, Shared's
#     SceneAlphaMode.Additive (`69a7c34a2`, verified; docs/formats/oblivion-psp-blend-tables-20261028.md): entries
#     2/3 emit ALPHA(ADD, SRC_ALPHA, FIX) with DFIX 0xFFFFFF (0x158760; GU factor table 0x2EB000, fix table 0x2EB030;
#     emulated), entry 3 then stores the blend EQUATION word back to ADD (0x227050(4, 0): driver +0x14C = 0x34F7BC, no
#     dirty bit, so it shows only at the next blend change; 2007-4-27 sets dirty 0x200). Drawn additive: placed 117 /
#     1,804 / 2,899 / 2,931 / 2,931 / 265, dome 114 of 562. ⚠ The EBOOTs are PRX: driver addresses need type-A
#     relocation (0x34F670, not 0x4C338). ⚠ 2006-6-9 is another compile: entry 0 sets SRCALPHA/INVSRCALPHA itself and
#     entry 3 is REVERSE_SUBTRACT (0x138434; no retail atomic), drawn Blend with a warning; OblivionPspBlendTableRules
#     picks the column by the pack's persistent row (2007-4-27's entries 0, 4, 5, 6 Assumed standard). An
#     in-place-table atomic through entry 0 keeps the world's classes. Stated approximations (native rows): table 0
#     inherits the previous item's blend (drawn Blend); a subtractive particle (fx mode 2, 0x166ED8) flushed before
#     glows would leave the equation subtractive (emulated; retail occurrence open); the GE adds stored 8-bit values,
#     Shared linear ones into an sRGB target (about 10 to 15 of 255 either way); the source alpha after the texture
#     function is untraced; Shared draws every Blend before every Additive; dome glows draw with the zone fog on, placed
#     ones with it off (BMT draws no fog); in-place Blend atomics write no depth in Shared. The PSP start-view
#     thumbnail recipe is v3 (`815afdca7`: the split scene; stored v1 and v2 tiles are not served).
#     MatFX UVs at the identity, not a time of the UV animation (every 0xA06 callback runs the UV update 0x1561B8
#     first). Lit only with the GEOMETRY's 0x20, by the
#     lights with flags & 1, point lights by sphere overlap. Hub_1's 5 NaN normals read via
#     RwClumpNormalPolicy.AllowNonfinite. 2007-1-31: 1,448 placements, 3,814 atomics, 128 emitters.
#   Oblivion PSP GR.ARC MEMBERS cataloged (`0f7fe0f02`, OblivionPspMemberCatalog): a member's resources are listed by
#     ORDINAL, the index among its 0x0716 chunks, the same under the flat and the strict walks (member census M11:
#     equal wrapper counts in all six builds). A model (a CLUMP, or an RWS whose top level holds a 0x10 CLUMP, the
#     first) has the address <member>/<NNNN>.clump|rws, four digits (the most resources in one member is 201, census
#     M3); ordinals are NOT comparable across builds. Labels: the wrapper name, else the
#     authoring stem, else the attaching entity's name, else the role and ordinal; a label that repeats within a member
#     gets ' (resource N)' (among models: one member in 2006-11-21, one in 2007-4-27, census M4L). A member that is one
#     whole 0x16 chunk is a loose dictionary (2006-6-9's five NAME.txd); every other member is read strictly, and the
#     members it refuses are exactly those named .jpg, .jpeg, .png, .xml, .sdb, .log or .db (50 / 11 / 11 / 11 / 11 /
#     13; OblivionPspMemberCatalogRetailTests asserts it by name). Bounds: 64 MiB a member, 1,024 resources. The census
#     is the explicit Tool test OblivionPspMemberCensusTool (RUN_BUCKET_B=1, --explicit on; output under %TEMP%).
#   Oblivion PSP member MODELS read alone (`f29fefb97`, OblivionPspMemberModel, format bmt.oblivionpsp.clump): one
#     CLUMP, or an RWS's first CLUMP, of a GR.ARC member is the zone path's emission of one
#     placement at the IDENTITY (ReadClumpBytes, PlaceAtomics, AppendClump: the root's stored matrix discarded as the
#     placing attach does, and as the holder attach 0x3F6C does when it equips a clone; in play the holder update
#     0x3FF8, called from 0xA4E0, then sets the clone's root each update from the bone's matrix combined with the
#     character's frame; READ 2007-1-31 (`04ed3ac13`; the program reading of the boot images, two readers); the
#     identity stays right for a model shown alone), UNLIT (READ 2007-1-31: PspAtomicAllInOne's lighting callback
#     0x1F2110 lights a 0x20 geometry only from the CURRENT world, the world of the camera being drawn, with its
#     global lights whose flags carry 1 and the local lights tied to the model's sectors, else lighting off;
#     2006-11-21 has the same callback and no such extra pass was found there (partly read); 2007-4-27 has the same
#     rule with a mask taken from the atomic, Inferred 1 in practice, and a lighting-off switch, Inferred transient
#     (partly read); a model read alone is in no world, so material x prelit; worn and held models are clones in the
#     zone world; the game DOES light a menu model, the INVENTORY PAPER DOLL, an entity spawned from the class stream
#     CEnemyBehaviourLoot.PaperDoll while the menu is open (0x13367C), with the zone world's lights plus an added
#     type-2 ambient of (0.75, 0.75, 0.75) (0x8AAC8..0x8AB24; of 2006-11-21, 2007-1-31 and 2007-4-27 the pass is
#     found in 2007-1-31 only, 2007-4-27's doll pass not checked); BMT lights neither), in clump order (the clone's:
#     READ 2007-1-31, every shown model is a clone (the paper doll's body Inferred) and the only raw clump draw is
#     the characters' offscreen shadow 0x7C7CC; the CZone constructor 0x87A78 would add a raw clump it attaches, and
#     no CZone attaches one in the six packs (Measured); no data word, code-formed address or tail jump reaches the
#     draw entry points; atomics drawn alone outside a clump draw not checked), skins in bind pose, emitters drawing
#     no mesh. Texture context by family (OblivionPspMemberTextureContext): a PERSISTENT STREAM binds through its own
#     dictionaries stored BEFORE the model, then only the streams loaded before it, newest first (READ in
#     2006-11-21, 2007-1-31 and 2007-4-27: the boot reads the streams one after another, each stream's chunks in
#     stored order, chunk loops 0x177EE4, 0x1850E4 and 0x20C6FC, and a clump's materials bind while its chunk is
#     read (the 0x716 handler chain to the find read in 2007-1-31, handler and LoadAsset masked-identical in
#     2006-11-21, the handler not compared in 2007-4-27, whose clump create reads the clump from the stream);
#     Inferred in 2006-6-9, 2007-1-11 and 2007-2-1, whose stream read was not read; near miss on 2007-1-31's Armour:
#     oldest first changes 'boots' to Body2's 'Boots', and neither 'plece' nor 'sukna'); every other member through
#     its own dictionaries and every persistent stream (Inferred: class streams load at run time, the PaperDoll menu
#     0x1336E4 one such load, and one loaded during a zone may also see that zone's dictionaries before the
#     persistent ones, which BMT does not search; the three ClothSack names of 2007-4-27 stay Open); a zone's model
#     (Assumed, as before) through the zone's chain (own,
#     persistent,
#     loose NAME.txd as G). A name that binds nowhere is a WARNING with the name and the entries that hold it ("held by
#     ..., which this model's context does not load"), never 'unbound': 0 / 3 / 1 / 1 / 1 / 5 names of the models no
#     drawn
#     entity chooses (PSP-CLUMP member census M2). Against 'all streams newest first' the persistent rule takes another
#     dictionary for 55 names in 2006-11-21 and 74 in each 2007-1 and 2007-2 build (M12) and leaves no name unbound that
#     the other binds; the two rasters decode to DIFFERENT pictures for 2 of the 55 (one at another size) and 27 of the
#     74
#     (16 at another size), and to the same pixels for the rest (M12P). The pack's blend table rule is Inferred
#     to hold for a model drawn alone. Bounds, before any decode: 65,536 triangles over the atomics (census M8 maximum
#     3,896, 2007-4-27) and 4 MiB of decoding admission (M8 maximum 688,448). Each approximation is an information row
#     (bmt.oblivionpsp.member.texture-context, .unlit, .clone-order, .no-mesh), the document's first rows (Shared's
#     export keeps 16); a member miss text is cut to 2,048 characters.
#   Oblivion PSP loose NAME.txd members in Explore > Assets (`8c22de54e`, OblivionPspDictionaryImages): a member of a
#     GR.ARC layer at the tree root whose name ends .txd (2006-6-9's five, census M10 ext|txd; no other build has one)
#     lists as a Texture by its name and its layer, with no read; its tile is its first raster and its preview steps
#     through its rasters, one frame per raster in stored order, each the base level as RwPspTexture decodes it. The
#     member is read under the zone path's 64 MiB dictionary bound BEFORE any whole read (one listed larger is not read
#     and is declined with the bound), and a copy read from another layer is refused; the rasters of one member decode
#     together
#     under 256 MiB of the decoder's conservative admission. The preview shows each raster as a frame WITHOUT its name
#     (the status line gives the size and the frame index; each frame carries the raster's exact name, else "raster N",
#     as its label, unread there), and a raster that does not decode is not reported to the user while another raster
#     of the member decodes (it is named only when none does); both are open (the backlog's UMD image and Assets
#     item). The image route stands before the map card, so such a member shows its rasters, not its zone's card; the
#     zone member itself keeps the card.
```

## Notes that followed `classic map` in the command list

```text
classic map export <PSP tree|ISO|CHD> --world-entry oblivion-psp/zone/<key> -o <dir>  # Oblivion PSP (`815afdca7`): the 2D map's default top view through the map's own surfaces (BuildTopViewAsync; a failed instance refuses), <entry id>_top.png (e.g. oblivion-psp_zone_shelf_top.png; characters outside A-Z a-z 0-9 _ - . as _), --scale an existing power-of-two level in px a world unit (automatic: the finest within 4,096 px); --colors stored = the stored-color world picture (no placed objects or markers, its own size, no --scale), <entry id>_stored.png; --storey and the Arena options refuse; both PNGs STAGED (OblivionPspTopViewCommandSupport, OblivionPspMapExportCommandTests)

# ⚑ Oblivion PSP WORLD MATERIALS AND LIGHTS READ from the EBOOT (`c4c75c04`; materials investigator + binding
#   verifier, TestOutput/oblivion-psp-materials-verify-20261014/REPORT.md section 3;
#   docs/formats/oblivion-psp-world-materials-20261015.md): the GE samples by the BOUND RASTER's +0x68 word, never the
#   material's (0x1103 -> nearest; RW mirror REPEATS); a MIPMAP raster's GE levels come from its WIDTH (128 four,
#   64 three), sampled only under a mip min filter and carried as authored mips; Blend / Mask / Opaque over those
#   levels (2007-1-31 835 / 506 / 15,341; level 0 alone is the near miss). Every world material is unlit with the GE
#   lighting baked per sector into the vertex colors: unlit = material x prelit ALWAYS (not only with 0x40); lit (the
#   zone's own CColorLight world lights, flags & 2) = prelit + trunc(255 A [x M with 0x40]) + DMC x light x N.L,
#   greybox Pp 0 (2007-1-31: 43 of 72 zones lit, Rhalta_2 +30); a world without flag 0x20 draws every sector unlit
#   (0x1F3848, none in retail). ⚠ 2007-4-27 lights put a NAME at command 0; the layout is decided ONCE PER PACK
#   (Assumed: retail cannot tell it from a per-zone choice). Binding READ for all six builds (TEXTURE BINDING block
#   above). ⚠ Shared lowers no blend + alpha test pair: the GE state (ALPHA 0xDF000032 with ATST 0xDBFF0006, depth,
#   cull, draw order) is a native row (bmt.oblivionpsp.world.render-state). The 2D map's stored-color picture keeps
#   the stored colors (owner call); its default picture is the top view (`815afdca7`, Oblivion PSP WORLDS above).
# ⚑ Oblivion PSP FRAME CLEAR READ (classic-frame-clears-20261022.md section 4): the 2007-1-31 camera controller
#   clears every frame (0x21162C; calling it RenderWare's camera clear is Inferred) to zone+0x154, the zone's LAST
#   CZone command 6 R, G, B (reader 0x889A0 slot 6; alpha ignored; none = black, 0x87D74):
#   OblivionPspWorldZone.ClearColor, strictly 4 bytes. Slot 6 also found in 2006-11-21, 2007-1-11 and 2007-2-1
#   (their clear path Assumed); 2006-6-9 (17 CZone commands, not 18) and 2007-4-27 Open. A CSkyDome (22 of 72
#   zones) draws over it first, as Shared's camera-centered sky; the display's 5650 or 8888 format is Open.
```

## Oblivion PSP: the string databases (`.sdb` and `String.db`)

- **Layout** (Measured on the 30 `.sdb` members of five builds and the June 2006 `String.db`; little-endian): u32
  version (2), u32 N, N pairs of u32 key and u32 text offset, then the text heap to the member's end: UTF-16LE
  strings, each ended by one 0x0000 unit. A text offset counts UTF-16 UNITS from the heap's start, never bytes: as
  units every offset lands on a string's first unit, as bytes only 20, 42, 41, 41 and 100 do in the five later builds
  and 16 of 1,059 in June 2006. The heap is tiled exactly by the strings the keys name; several keys may name one
  offset.
- **Two forms.** The five builds from 2006-11-21 ship six `.sdb` files named per language (US and UK English,
  French, German, Italian, Spanish), byte-identical within each build; keys rise strictly. The June 2006 build ships
  one `String.db` (1,059 keys, 919 heap strings): keys in stored order (543 descents in 1,058 steps), full 32-bit
  values (610 of 1,059 above 0x7FFFFFFF). BMT reads `English__United_States_.sdb` (else the first `.sdb` that
  parses) and compares the others byte for byte; a differing file is reported on its OPAK record (`Strings`), never
  turned into records; `String.db` is read only where no `.sdb` exists. Which file the game opens is not read. By eye
  the June texts also hold texts of another game on the same engine (comic and movie titles).
- **A key is the hash of the text's id name** (Measured from data; nobody read the program): in the later builds
  `h = h * 33 + byte` over the ASCII name, 32-bit wrap, start 0, then `& 0x7FFFFFFF`
  (`OblivionPspKeyHash.AddFold31`); in June 2006 `h = (h * 33) XOR byte`, no mask (`XorFold32`). The rule is taken
  from the member's name. The names lie as plain ASCII in the pack (in Quests, GlobalStream, journaldata.xml, zones
  and other members, and in the pack's own name table) and in the boot file (`PSP_GAME/SYSDIR/EBOOT.BIN`; 2007-1-11
  `BOOT.BIN`). BMT names a key when exactly one distinct maximal run of 5 to 64 `[A-Za-z0-9_]` bytes of the whole pack
  file and the boot file together hashes to it, by the member's own rule. The boot file's bytes are searched for such
  runs as data: no instruction is decoded, no structure of the file is followed, and the program is not read.
  Measured: the pack and the boot file name 773 / 907 / 909 / 909 / 910 keys of 2006-11-21 / 2007-1-11 / 2007-1-31 /
  2007-2-1 / 2007-4-27 and 234 of June 2006's 1,059, none with two names. The pack read by itself, without the
  install around it, names fewer keys (694 / 808 / 810 / 810 / 783 in the later builds: no boot file). `stats`,
  `list`, `show` and `diff` never read it so: given a GR.ARC inside a tree they open the tree, with its boot file,
  and a GR.ARC outside a tree is not opened as an install. Short runs crowd the low keys: `Rat`, `SAS`, `Rc2`,
  `RbS`, `SB2` all give 000169C7, and `pHT1` alone gives 003EA7BD, so names under five characters are ignored (the
  boot file names that key `skillup_restoration`). The scan is cached per pack and boot file within a process.
- Strict reader `OblivionPspStringDatabase`: two refusals of size (over 4 MiB; under 8 bytes) and eight of structure
  (version other than 2, a count that does not fit or exceeds 65,536, an odd heap, a key twice, an unterminated
  string, an offset past the heap or inside a string) refuse the member, each the sign of a wrong reading; key order,
  keys above 0x7FFFFFFF, unreferenced strings and control units are counted and stated. Texts keep 0x0D (3 to 17
  texts a later build), 0x0A (22 units in 9 texts, June 2006 only) and the tab (2 units, June 2006 only) as stored;
  the reader's `Escape` writes a text on one line (CR as `\r`, LF as `\n`, any other unit below 0x20 as `\uXXXX`,
  the tab `\u0009`), and a record's FULL name folds CR and LF to spaces instead.
- **Records** (`290982c06`): one `OPST` per key (FormID domain 0x70, index `key & 0xFFFFFF`, no index shared in any
  build; EditorID the id name, else `Sdb_<KEY>`, also when the name is a pack entry's EditorID, as `Rhalta_1` to
  `Rhalta_7` are in the 2007-1 and 2007-2 builds; fields Key, IdName, IdNameStatus, IdNameCandidates, EditorIdNote,
  Text, TextEscaped, Length, Offset, KeysAtOffset, File): 1,059 / 1,167 / 1,493 / 1,496 / 1,496 / 1,894 from 2006-6-9 to
  2007-4-27, after the OPAK records. `show` finds one by its EditorID (the name, or `Sdb_<KEY>` where the name is
  not the EditorID) or by `0x70` and the key's last six digits, never by the bare key. Each string member's OPAK
  record carries `Strings` (read, identical, differs, refused or not read, and why). A pack entry whose EditorID one
  string's name equals, ignoring case, gains `StringKey` and
  `StringText` (0, 21, 23, 23, 12 entries in the later builds, none in June 2006: zones `Rhalta_2` "Rhalta Zone 2",
  test rooms `CharTestFive` "Test Room Five", armours `ARM_LIGHTELVEN` "Elven Armour"); that the game shows that text
  for the entry is Inferred. Each `stats`, `list`, `show` and `diff` on a build reads the whole pack and the boot
  file once (13 to 216 MB; out of a `.chd` it is decompressed), and every entry-shaped member once more for the item,
  rule, icon, conversation and quest records. `diff` takes two files (each build's GR.ARC or its
  image; a build folder is refused, as for every game); it pairs strings by key and reports a pair
  changed when its EditorID or its FULL name (the text on one line, cut at 60 characters) differs: every measured
  text change shows (29, 6, 0, 20 between consecutive builds), but a string whose EditorID is its name in only one
  of two builds (the name is stored in one only, or is a pack entry's EditorID in one) is reported as changed by
  EditorID (97, 1, 0, 216). June 2006 and the later builds key their texts by different rules, so across them `diff`
  pairs strings only by chance (Inferred: about 0.07 expected pairs for 1,059 and 1,167 keys over 2^24 indexes).
  A text with a unit `show` cannot display (0x0D, 0x0A, a tab, any unit below 0x20, or a backslash) carries
  `TextEscaped`, the reader's escape of it, beside the stored `Text` (10 / 3 / 12 / 12 / 12 / 17 strings from
  2006-6-9 to 2007-4-27), and an entry carrying such a string has `StringTextEscaped`.
  Nobody has looked at the records in the app.
- `classic text <tree|iso|chd|GR.ARC|.sdb|String.db>` (`a46740f7d`) prints a header (the member read, its keys and heap
  strings, the keys named, and whether the names come from the pack and the boot file or from the pack only), one line
  per other string member with its status, then one line per key in table order: the key's eight hex digits, the id
  name when exactly one stored name gives the key, and the text with `\`, CR and LF escaped (`\\`, `\r`, `\n`; other
  units below 0x20 as `\uXXXX`), so one text is one line. A loose `.sdb` or `String.db` prints no names (no pack to
  search); the June 2006 table adds a line "keys in stored order". No new option: `-s all` or `-s text` prints the
  strings of a tree or an image, any other source nothing; `-f` matches the hex digits, the name or the stored text.

## Oblivion PSP: conversation and quest resources

- **The block container** (`5b5f249c4`, `OblivionPspBlockResource`; Measured by the layout studies of 2026-11-17 on all
  229 `rwID_CONVERSATION` and `rwID_QUESTS` resources of the five builds that have them, and on the `rwID_ITEMS`,
  `rwID_RULES` and `rwID_ICONS` resources of the same builds; little-endian): u32 type word (0x1100 conversation,
  0x1108 quests, 0x1101 items, 0x1104 rules, 0x1400 icons), u32 L, u32 2, u32 0xFFFF, u32 1, u32 B, the B-byte block,
  u32 N, N pairs of u32 field offset and u32 target offset (both from the block's start; 0xFFFFFFFF is a null pointer),
  eight 0xFF; L = 0x18 + B + 4 + 8N + 8 on every one. The pairs name every pointer field of the block, null ones
  included; the stored words at those fields are the build tool's heap addresses (Inferred from their strides) and are
  never needed. The type header differs by type (conversations and quests open with their array pointers; items, rules
  and icons with a u16 count, two unwritten bytes and one array pointer, then one record array and a pool of C strings),
  so the container reads no type header: each type's reader checks its own word and header. `rwID_COMBATCOLLISION` is
  not this container.
- **What it refuses and what it only notes.** The payload handed over is exactly the wrapper's payload length (its 0 to
  3 bytes of `X` stripped); the wrapper's length word equals L on 229 of 229 conversation and quest resources and on
  14 of 14 item, rule and icon resources (Measured). Refused, each with the found and the expected value: a payload
  under 0x24 bytes or over 1 MiB (the largest is 81,837 bytes, the 2007-4-27 items); L not the payload's length; B or
  N that do not close L; an end mark that is not eight 0xFF; a pair whose field is not a multiple of 4, leaves the
  block or occurs twice, or whose target is neither 0xFFFFFFFF nor below B. Read and noted, never refused: a word at
  +0x08, +0x0C or +0x10 other than 2, 0xFFFF, 1, and a null pair whose stored word is not 0 or a set pair whose stored
  word is 0 (neither occurs in retail). Read in the program reading of the 2007-1-31 boot file: the loader reads two
  words and discards them, then the block length and the block, checks none of the words 2, 0xFFFF and 1, and applies
  the pairs in place without a check, leaving a null pair's stored word as it is. Inferred there: the type word, L and
  the word at +0x08 are a chunk header consumed before the loader, so the two discarded words are those at +0x0C and
  +0x10.
- **Claims** (`OblivionPspBlockClaims`): a type's reader proves that its records, status bytes and pool strings tile the
  block exactly (a string start may be named by several pointers; a record range is claimed once) and that the pointer
  fields of its layout are exactly the pairs' fields. Exact tiling shows the record sizes, the pointer set the field
  shapes; the studies' scripted wrong layouts (148 to 318 a build) were all refused, at the family, tiling, pointer-set
  or record-start checks.
- **Finding them** (`OblivionPspBlockResourceScan`): one scan per load reads every entry-shaped pack member once (a
  member under 12 bytes, or whose first word is neither a class registry 0x071C nor a named resource 0x0716, is skipped
  and counted) and keeps the payloads whose wrapper type name is EXACTLY one of the five, ordinal and case-sensitive,
  with the member's name and the resource's ordinal (its index among the member's 0x0716 chunks, as in the member
  catalog). A member the strict entry reader refuses, a member over 64 MiB and a payload past the 16 MiB kept bound are
  noted. Measured: 0 / 18 / 35 / 35 / 35 / 30 conversation and 0 / 5 / 17 / 17 / 17 / 20 quest resources from 2006-6-9
  to 2007-4-27 (none of the five type names occurs among the 13 type names of the June 2006 pack), no other type name
  holding CONVERSATION or QUEST; one item and one rule
  resource in each of the five later builds, one icon resource in each but 2006-11-21. The conversations sit in the zone
  members in 2006-11-21 and in Quests from 2007-1-11 on (in the 2007-1 and 2007-2 builds six of them also as copies in
  seven zone members; copies Inferred from equal L, B and N); the quests in Quests, with one in GlobalStream in
  2006-11-21 and a copy of one there in the 2007-1
  and 2007-2 builds; the item, rule and icon tables in GlobalStream.
- **The wrapper's length guard** (`5b5f249c4`): a `0x0716` body shorter than its header length word and its 8-byte tail
  (under 12 bytes) is refused with its length. Before, a body of 4 to 7 bytes passed the tail check (its length less 8
  went negative and wrapped) and its header slice threw. No retail body is that short (Inferred: 7,657 of 7,657
  wrappers tile their fields).
- **The quest resources** (`9176301ba`, `OblivionPspQuestReader`; type word 0x1108, little-endian). Three record
  layouts, chosen from the stored pairs alone, never by a date: the pair at block offset 0 names the type header's end,
  0x14 for H14 and 0x10 for both H10 families; under 0x10 a pair at block offset 0xF4 (a 236-byte Quest's status
  pointer, inside a 248-byte Quest's zero run) names H10Quest236 and is tested FIRST, because a pair at 0x100 (a
  248-byte Quest's status pointer) also exists there when the Stages follow the Quest at once; else a pair at 0x100
  names H10Quest248. Measured by the layout study of 2026-11-17 (exact tiling and the pointer set on all 76 quest
  resources): H10Quest236 in 2006-11-21 (header 0x10 with three pointers and three count bytes; Quest 236 bytes,
  Stage 56 with the Quest as parent, Objective 68 with its type at +0x40), H10Quest248 in 2007-1-11, 2007-1-31 and
  2007-2-1 (Quest 248, Objective 88, type at +0x54), H14 in 2007-4-27 (header 0x14 with four pointers; Quest 248 with
  a Stage list pointer at +0xB4, a 20-byte Stage list, Stage 56 with the list as parent, Objective 88). A Quest holds
  five hashed names (a u32 and a 32-byte buffer: name, a second name of hash 0, title, description, icon), the Stage or
  list count at +0xB8, pointers to pool strings at +0xC0, +0xC4 and +0xC8, a zero run, its status pointer and element
  count; a Stage its Objectives, a pool string at +0x0C, a text key and its id name; an Objective five pool string
  pointers (+0x04 to +0x14) and a type byte. Measured totals: 7 quests, 16 Stages, 23 Objectives (2006-11-21); 19, 57,
  64 in each 2007-1-x build; 22 quests, 22 lists, 70 Stages, 76 Objectives (2007-4-27); Objective types 0, 4 and 5 only.
  The reader refuses a resource it cannot read whole (another type word, no family, a pointer that names no record
  start of its array, a null pointer with a count, a child run that does not cover its array exactly once, any byte
  unclaimed or claimed twice, a pointer field without a pair or a pair without a field) and reads, with a value finding
  under the study's check id, every value outside what every retail resource holds (0xCD fill, element numbers, status
  values other than 0, hashes and keys against the fold of their names, the zero runs, the Stage list's
  `FF 00 00 00 00` at +0x0C, a parent pointer naming another record, Objective types other than 0, 4 and 5); a type 5
  Objective that holds a string is a content note (one in each of the four later builds, RP1_PQ4). The synthetic
  controls: 17 wrong layouts (one record size changed, or another family's tables) are refused, 9 resources whose
  neighboring fields hold different values are read with the written values. Read in the program reading (marks as
  VERIFY.md gives them): a quest of status 0 starts when it hears its start name (rule 14, Read by both for 2007-1-31,
  by one for 2007-4-27); a Stage made current makes its Objectives listen for the strings at +0x08 and +0x10 and
  prepare those at +0x0C and +0x14 (rule 15, Read by both, 2007-1-31 only), which is why the model calls them trigger,
  sent when met, fail trigger and sent when failed; the Objective types (rule 16, Read by both on 2006-11-21, 2007-1-31
  and 2007-4-27; 1 and 2 are met when the payload DIFFERS, Read by one); Stages advance in stored order (rule 17,
  Read by both, 2007-1-31); only Stage list 0 runs, its index at Quest +0xBC only ever set to 0 (rule 18, Read by
  both, 2007-4-27). In 2007-1-31 the string at +0xC0 is the done name and the one at +0xC4 the failed name (read by
  both readers: the quest code registers both as senders, sends the first when the last task completes and the second
  when a task fails); in the other builds which is which is Inferred from the stored texts (`_Done`, `FAILED`). Stage,
  Stage list and Objective are the study's names;
  the data's own words are task and goal.
- **Conversations** (`7e15806d0`, `OblivionPspConversationReader`; little-endian). Three layout families, told apart by
  the target of the fixup pair at block offset 0, the type header's length, never by a date (Measured, the layout
  study of 2026-11-17): H28 in 2006-11-21 (five pointers and five u32 counts; Conversation 44, State 20, Line 140,
  Choice group 8, Choice 148 bytes; the action text inline at +0x48 and +0x68; no element numbers, no status bytes, no
  Line target), H1C in 2007-1-11, 2007-1-31 and 2007-2-1 (five pointers and five count bytes; Conversation 52 with a
  status pointer and an element count, State 20 in another field order, Line and Choice one 140-byte shape, the
  target at +0x88), H24 in 2007-4-27 (seven pointers and six count bytes; Conversation 52, State 24, Block 8, Line 44,
  Choice group 8, Choice 80 with an owner pointer and a 32-byte tag, Action 64; the Action array has no count, it is
  the sum of the Lines' and Choices' counts). The record and field names (State, Block, Line, Choice group, Choice,
  Action, target, next, tag) are the study's; conversation, choice, task and goal are the data's own words. The
  reader refuses a type word other than 0x1100, an unknown header length, a null pointer with a count, a pointer that
  names no record start of its array, a run past its array, a record named by two runs or by none, and any layout
  whose records, status bytes and header do not tile the block exactly with exactly the fixup pairs' pointer fields.
  It keeps every stored value (the 36-byte zero runs and the H28 words at +0x88 and +0x90 by place) and lists value
  findings (a value outside its measured domain, read and shown, named by the study's check: C8, C9, C10, C11, C12,
  C14, C15, C16) and content notes (C14: a State number stored more than once, a stored start of 255, a Choice target
  of 255, an H28 Choice target whose State holds another number). Inferred (from the array sizes and the set bits;
  held by the study's C11): status of element e: byte e / 4, bits 2 (e mod 4) and up. Measured: on the study's checks, 0
  desynchronised and 0 silently mis-valued of 153 conversation resources,
  and every scripted wrong layout refused; the reader's synthetic tests hold 20 wrong-size and cross-family controls
  that must be refused and 14 neighboring-field controls that must be read as written. Read in the program reading
  (`VERIFY.md` rules, both readers
  unless said): the stored start is the current State, and a number names the FIRST State in stored order that holds
  it, 255 or a missing number none (rule 2; 2006-11-21, 2007-1-31, 2007-4-27); a Line or Choice target moves the talk
  at once (rule 3; 2007-1-31, 2007-4-27) and next applies when the talk ends, 255 included (rule 4; 2007-1-31,
  2007-4-27; in 2006-11-21 a Choice of target 255 closes the talk without next); in 2006-11-21 a
  Choice target is a State INDEX (rule 5), which the reader applies to the H28 family (Inferred: each build's program
  reads its own family); an Action text splits at its
  first space into a message name and its parameter (rule 10; 2007-1-31, 2007-4-27); a tag is filed under the text
  after its first space and `CONV <tag> ON` offers the Choices filed under it, any other word withdraws them (rule 11;
  2007-4-27). Nothing of 2007-1-11 or 2007-2-1 play is read. The study's totals (Measured; records over every place,
  copies included), which the reader's retail test pins: conversations 100 / 95 / 95 / 95 / 91, States 212 / 236 / 236 /
  236 / 275, Lines 381 / 400 / 400 /
  400 / 448, Choices 170 / 177 / 177 / 177 / 215, Actions 12 / 37 / 37 / 37 inline and 79 records, for 2006-11-21 to
  2007-4-27.
- **Conversation and quest sets** (`b80d9f304`, `OblivionPspTalkResources.Load`, one call per pack after the block
  resource scan and the string database load; little-endian data). Every conversation and quest payload is read; a
  refused one is listed with its reason and adds no place. Two places are ONE entry when their names are equal
  ordinally and their content keys (`OblivionPspContentKey`) are equal byte for byte, never by a hash. The key is the
  layout study's census rule: the family name and 0x00; the top record and every record after it in walking order
  (each State, its Block and Lines or its Lines, its Choice group and Choices, an H24 Line's or Choice's Action
  records right after it; a quest's Stage list before its Stages, each Stage before its Objectives), each as its
  stored bytes with the four bytes at every pair-listed offset set to 0, followed by one mark per pointer field (0x00
  null, 0x01 set, 0x02 with the pool string's bytes and 0x00); then the status bytes. So the 0xCD fill, the zero runs,
  element numbers, the State word and the status bytes count; stored addresses, block offsets, array order and
  indexes into the resource do not. A name with several contents gives variants numbered by position in the pack (the
  first met is 1), so another build may number them differently. Measured (the census of 2026-11-17, which the
  retail test pins): conversation places / names / entries 100 / 60 / 60 (2006-11-21), 95 / 77 / 80 (2007-1-11,
  2007-1-31, 2007-2-1), 91 / 84 / 87 (2007-4-27); quests 7 / 6 / 6, 19 / 18 / 18, 22 / 22 / 22; Opening_Scene,
  Q2_TALK1 and Q3_TALK1 have two contents in each of the four later builds. Texts are looked up by key in the ONE
  database the pack reads (the United States `.sdb` in every retail build), never in another language: present,
  absent, no database, or not stored (a title or description of hash 0). Measured, key occurrences over places
  checked / present / absent: 579 / 578 / 1 (2006-11-21), 660 / 613 / 47 (each 2007-1 and 2007-2 build), 760 / 715 /
  45 (2007-4-27). Equal texts are ordinal on the whole
  stored text: an Action text and a quest string at +0xC0, +0xC4, +0xC8, a Stage's +0x0C or an Objective's +0x04 to
  +0x14, both ways; and each `CONV` Action with the Choice tags filed under its tag (rule 11, Read by both,
  2007-4-27). An equal text is a fact of the data; what the game does with it is a rule of the program reading for
  the builds it names, never this list's.
- **Conversation and quest records** (`b80d9f304`, `OblivionPspTalkRecords`): one `OPCV` per distinct conversation
  (domain 0x71) and one `OPQU` per distinct quest (0x72), after the OPAK, OPST, OPTM, OPAC, OPIT, OPRU and OPIC records;
  index `ClassicNameHash.Of` of the stored name, or `name#k` for a name's k-th content, 24 bits; two identities of one
  index throw (the hash ignores case, so two names that differ only in case would throw: none does in retail, Measured,
  0 collisions and 0 case-only groups per build and over the five builds). EditorID the name, `name__k` for the k-th
  content, else `Conv_` or `Quest_` and the index with `EditorIdNote`. Every record of a name with several contents
  says so first (`Variants`). Up front a conversation shows the State a talk opens in (`Opens`) and every State's lines
  and choices in stored order (`Lines`); a quest its title, description, start name and its tasks and goals (`Tasks`);
  then at most three sentences of `HowToRead`, `Rules` (each rule a sentence uses, quoted once with its mark and the
  builds it was read for), `Basis`, and the details. Measured counts: OPCV 60 / 80 / 80 / 80 / 87 and OPQU 6 / 18 / 18
  / 18 / 22 from 2006-11-21 to 2007-4-27, none in 2006-6-9. The member's OPAK gains `Conversations`, `Quests` (its
  resources and records, refusals, findings outside any record) and `BlockResources` (the block resource scan's notes).
  The records use the one block resource scan of each load.
- **The rules a record states** (the program reading of 2026-11-17: two readers on 2006-11-21, 2007-1-31 and
  2007-4-27, each rule marked; nothing of 2007-1-11 or 2007-2-1 is read). A rule is printed only for the build it was
  read for AND that build's layout family (conversations H28 / H1C / H24, quests H10Quest236 / H10Quest248 / H14);
  any other build says "not read for this build", a read build with another family "not read for this layout". The
  marks (both = read by both readers, one = read by one reader, - = not read for that build):

  | Rule | Sentence (where the builds differ, each build's own clause) | 2006-11-21 | 2007-1-31 | 2007-4-27 |
  | --- | --- | --- | --- | --- |
  | 1 | A character's conversation is found by the hash of its conversation name: the first registered conversation, in registration order and then stored order, whose stored hash equals it is used; the stored name is not compared. | - | both | both |
  | 2 | The stored number is the conversation's current State, shared by every character that uses it; a talk opens in the first State in stored order with that number, and with 255 or a number no State has, no talk opens. | both | both | both |
  | 3 | A talk shows the current State's lines one per confirm, then its choice group; confirming a line sends its actions and then, when its target is not 255, moves the talk to the first State of that number at once; picking a choice sends its actions, marks it taken and, when its target is not 255, moves at once. | - | both | both |
  | 4 | When the current State has no line and no choice group left, or a choice of target 255 is picked, the State's next, 255 included, becomes the current State and the talk closes; 255 silences the conversation. 2006-11-21: the end of lines and groups applies next, but a choice of target 255 closes the talk without it. | both | both | both |
  | 5 | A choice's target is the index of a State in the conversation's stored order, not a State number. | both | - | - |
  | 6 | Leaving a talk (cancel, or the leave row) changes no byte of the conversation. | - | both | - |
  | 7 | A target that names no State: 2007-1-31 stores nothing, 2007-4-27 stores the number; either way the program then works on no State. | - | both | one |
  | 8 | 2007-4-27: every move and every talk start rewrites the State status bits (2 on the States of the old number, 1 on those of the new); 2007-1-31: only applying next, and a set-state from outside, rewrite them. A talk opens by the stored number, not by these bits. | - | one | one |
  | 9 | 2007-1-31: a taken line gets status 2 and the record after it 1 (also past the last line, read by one reader), a picked choice 2, and every choice of a group is shown. 2007-4-27: a choice is offered while its status is not 0. | - | both | both |
  | 10 | An action's text up to its first space is a message name, the rest its parameter; the second text travels as an extra word; the message is sent when the line is confirmed or the choice picked, before the target (several in stored order, 2007-4-27), and every listener of that name runs at once. | - | both | both |
  | 11 | A choice whose tag has a space is filed under the text after it; CONV with that text and the word ON offers the choices (exact, case-sensitive), any other word withdraws them; only resources registered before the message are touched. | - | - | both |
  | 12 | 2007-1-31 and 2007-4-27: a character listens to up to 8 names, and the number a message carries becomes the current State, unchecked. 2006-11-21: nothing outside a talk sets it. | one | both | one |
  | 13 | The conversation and quest status bytes are saved with the game; the current State number is not. | - | both | - |
  | 14 | A quest of status 0 with a start name listens for it; on hearing it the quest takes status 1, prepares its done and failed names for sending, shows a popup and makes its first task current. | - | both | one |
  | 15 | A task made current makes each goal listen for its strings at +0x08 (trigger) and +0x10 (fail trigger) and prepare those at +0x0C and +0x14; the task's name at +0x0C is sent. | - | both | - |
  | 16 | Goal types: 0 on its trigger; 1 and 2 when the number or float it carries DIFFERS from the parameter (read by one reader); 3 when the text equals it; 4 an item and a count; 5 the moment it becomes active (2006-11-21: 5 and above never); 6 and above never. | both | both | both |
  | 17 | A task's result is 3 if any goal failed, else 1 if any is active, else 2; a finished task makes the next current, the last completes the quest and sends its done name; a failed task fails the quest and sends its failed name. | - | both | - |
  | 18 | Only the first task list of a quest ever runs, and when it finishes, the quest completes. | - | - | both |
  | 19 | A line's or choice's text is looked up by its key; key 0 or a missing key shows NO STRING. | - | both | - |

  Not stated by any record (Inferred, not reached, or depending on play in the reading): which copy of a hash wins,
  the path of a talk, when a task's text is shown, who sends MSG_AcquiredItem, whether the current State is reset on a
  zone change, the 2007-4-27 close path, a voice, the speaker's name.
- **States no stored edge reaches** (`b80d9f304`, `OblivionPspConversationGraph`): the details of an OPCV record of
  2006-11-21 (H28), 2007-1-31 (H1C) or 2007-4-27 (H24) list, in `NotReached` right after `StatesDetail`, the States
  that no line target, choice target or next reaches from the State a talk opens in (rules 2 to 5): a target or next
  names the first State of its number; a 2006-11-21 choice target names the State at that index and, as the number it
  leaves current, the first State of that number, and both are followed; 255, or a number no State holds, ends
  nothing; a start of 255 or of a missing number reaches nothing. Every stored edge of a reached State is followed
  whatever the talk's path, so a listed State is entered by no path through stored edges. States are listed by number
  (at most 8, then a count); a State that repeats a number has a sentence of its own ("never taken by number"). In
  2007-1-31 and 2007-4-27 a message from outside can still make a State current by its number (rule 12; who listens is
  zone data no reader reads); 2006-11-21 has no such writer. Not printed for 2007-1-11, 2007-2-1, another layout, or a
  record whose every State is reached. Measured (the graph script over the five builds, every control matching; the
  census's own closure agrees on all 100 / 95 / 95 / 95 / 91 places): of 60 / 80 / 80 / 80 / 87 OPCV records from
  2006-11-21 to 2007-4-27, 0 / 8 / 8 / 8 / 11 have a State not reached and 0 / 0 / 8 / 0 / 11 print the field; those
  list 0 / - / 15 / - / 18 States, one of them a repeated number's second State (HU1_SQ2_Viska) and three the States
  of Zurul_Intro, whose start is 255; no edge names a missing State in any build. 2006-11-21 has no choice whose index
  and number name different States (170 choices with a target), so its two readings of a choice target cannot be told
  apart in retail. The study's check C17 counted the NUMBERS no edge reaches per place (a repeated number's second
  State is invisible to it): 0 / 11 / 11 / 11 / 13 places in 0 / 9 / 9 / 9 / 10 resources.
- **What diff sees**: `diff` pairs OPCV and OPQU records by FormID and compares EditorID, FULL name and type, so a
  content change that keeps the first line or the title misses (Measured: 5 of 6, 2 of 2 and 1 of 1 changed records
  between consecutive builds kept their first line or title); a variant number is a position, so `name__2` of two
  builds may be different contents. Nobody has looked at the records in the app.

## Oblivion PSP: spawners and templates (OPAC, OPTM)

- **What the data holds** (Measured, the spawner study of 2026-11-17 over the six builds; little-endian, as every
  entity command). A placed spawner is an entity of class `CLootableSpawner` (June 2006: `CGenericSpawner`) in a member
  whose class registry declares a `CZone`: 7 / 246 / 492 / 492 / 492 / 36 from 2006-6-9 to 2007-4-27 (`CPlayerSpawner`
  is never one). Its `CGenericSpawner` command 0 names a template member of the pack (`CEnemyBehaviourLoot.*`, June
  `CEnemyBehaviour.*`; members of the four prefixes `CEnemyBehaviourLoot.`, `CContainerBehaviour.`, `CPlayerBehaviour.`
  and `CEnemyBehaviour.`: 3 / 43 / 38 / 38 / 38 / 29). What the program does with them is the rule table below; for
  the builds it does not cover, nothing is read. Two spawners of each 2007-1 and 2007-2 build name no template (in 2007-1-31 RhaltaOb_3 entity 50 and
  RhaltaOb_4 entity 29: the text is empty).
- **Layouts** (`OblivionPspSpawnerLayouts`, `d6a54f4f1`): the `CGenericSpawner` commands
  of every section of that name, counted together; the family key is the count AND the exact index set 0 to n - 1
  AND every anchor; a spawner failing any of them has no layout and keeps its commands by section and index.
  SPAWN_G1 (n 1, June): template 0. SPAWN_G23 (n 23, 2006-11-21): template 0, conversation name 1, start message 2,
  fixed messages 3 to 10 (3 holds `MSG_DISABLE_MOVEMENT`), behavior name 13, the word 0x80 at 22. SPAWN_G36 (n 36,
  2007-1-11, 2007-1-31, 2007-2-1): template 0, fixed messages 1 to 8 (1 holds `MSG_DISABLE_MOVEMENT`), the float 5 at
  13, conversation name 15, start message 16, listener slots 17 to 24, behavior name 25, effect name 30, the word 0x80
  at 35. SPAWN_G40 (n 40, 2007-4-27): template 0, despawn message 1, the float 5 at 5, conversation name 7, start
  message 8, listener slots 9 to 16, effect name 21, behavior name 22, the word 0x80 at 33. `CBaseSpawner` (13
  commands): trigger message 2, other message 11, death message 12. `CLootableSpawner` (141 commands): tag 0, shown-name
  key 1, then 64 pairs of a text and the word after it from 13. A template's `CEnemyBehaviourLoot` section: shown-name
  key 1, pairs from 12. The labels are BMT's names for stored positions; what the program does with a value is only
  what the rule table below says, for the builds it names. A text slot stores its empty value as `00 BF BF BF` and a word slot its zero as `00 00 00 00`; a command at an
  index no layout names is shown as a word and, when its four bytes also read as a padded text, as that text too.
- **Records** (`b80d9f304`, `OblivionPspActorRecords`): one `OPTM` per template member (domain 0x6F, the index of its
  member's OPAK record, so `CEnemyBehaviourLoot.PrisonGuard` is OPTM 0x6F694528 beside OPAK 0x4F694528; EditorID
  `Template_` and the OPAK EditorID), then one `OPAC` per placed spawner (domain 0x6E, index
  `ClassicNameHash.Of("<zone member>/<GUID D text>", 24)`, so Hub_1's spawner c1f4db5b-3893-42f6-9d97-30f10b5b18cc is
  OPAC 0x6E563F4C; EditorID the zone's OPAK EditorID, an underscore and the first 8 hex digits of the GUID,
  `Hub_1_c1f4db5b`, or the whole GUID with `EditorIdNote` when another spawner or record of the load has that
  EditorID, ignoring case), after the OPAK and OPST records. Measured: no two identities of a build, and no two of the
  585 over all six builds, share an index; no two short EditorIDs of a build are equal. Two identities of one index
  throw, never renumbered. The entity ordinal is a field (`Entity`), never part of an identity, so `diff` pairs a
  spawner by zone and GUID: between 2007-1-11 and 2007-1-31 all 492 pair, though only 382 keep their ordinal.
- **OPAC fields**: up front, the thing itself in one short sentence or value (no rule id, no command index):
  `Spawner` (2007-1-31: `Creates a character from its template when it hears "ZoneActivate", at most 1 time.`;
  2007-4-27 and 2006-11-21: that it creates a character, when and how often not read; in those three builds a text no
  member holds under that exact name: `Names a template that no member of this pack has under that exact name.`;
  other builds: `A spawner; this build's program was not read.`), `ShownName` (the name text; for builds other than 2007-1-31 with "by BMT's order of
  keys"), `Zone` (with the position), `Template`, `Conversation` (each only when stored), `HowToRead`. Then `Rules`
  (every rule the record's sentences use, quoted in full with its id, mark and builds) and `Basis` (the stored command
  behind each up-front line, with its rule ids), then, each only when it holds something, `StartMessage`,
  `ListenerSlots`, `TriggerMessage`, `DeathMessage`, `OtherMessage`, `FixedMessages`, `DespawnMessage`,
  `BehaviourName`, `EffectName`, `LootTag`, `Pairs` (each with its command index and the rule that gives it a
  meaning, or "not read for this build"); then `Layout`, `Entity`, `Matrix`, `Commands`, `Notes` and `EditorIdNote`
  (the last two only when any). A rule is used only when the pack's directory names a build whose program was read for
  it AND the spawner's layout is the one the rule's indices belong to (SPAWN_G36 for 2007-1-31, SPAWN_G40 for
  2007-4-27, SPAWN_G23 for 2006-11-21); the field names never change with the build. FULL name (BMT's choice in every
  build; rule Q8's order, read for 2007-1-31 only): the read database's text of `CLootableSpawner` 1 when that text is
  not empty, else of the template's `CEnemyBehaviourLoot` 1 when not empty, else of `psp_name_character`; a key with no
  string gives the key text; with no key text and no string for `psp_name_character`, the template text, else the
  zone's name (Hub_1_c1f4db5b is "Razoga", key 0x4A3EA6C1, by the database's own key rule; which hash the game uses
  for its lookup is not read).
- **OPTM fields**: up front `TemplateMember` (how many entities the member holds and which one is read as the
  template: the only one, else the first whose class is the text before the first dot of the member's name, as
  `CPlayerBehaviour.Oblivion`'s `CPlayerBehaviour`; else none), `ShownName` (rule Q8 only for a template entity of
  class `CEnemyBehaviourLoot`; else "not read for this class"), `SpawnedBy` (how many placed spawners name it;
  for 0 in 2007-1-31 who else loads it, rule Q15), `Model` (the entity's first CLUMP attachment, else its first RWS, as
  `member/NNNN.clump`), `Member` (the OPAK EditorID), `HowToRead`; then `Rules`, `Basis`, `Pairs`, `Resources`,
  `Entities`, `Commands`, `Notes` (each when any). Templates were read in the 2007-1-31 program only. FULL name: the
  text of the template's key, else the key text, else the text of `psp_name_character`, else the member's name.
- **OPAK fields**: a template member's record gains `Template` (its OPTM EditorID); a member with spawners, or one the
  spawner reader notes (a member it refuses, a spawner outside a zone, a bound reached), gains `Actors` (its OPAC
  EditorIDs and the notes). Every multi-line field holds at most 65,536 characters; past that it holds one sentence
  with its length, its entry count and the budget, and the member's `Actors` names the record (Inferred: no retail
  record reaches it).
- **The rules a record cites.** The actors rules come from a reading of the boot programs on spawners, templates and
  the characters they make (November 17, 2026), checked by a second reader the same day. A rule or part both read is
  marked "read by both readers"; one the second reader did not check, or read alone, "read by one reader". The second
  reader did not check June, the 2007-4-27 despawn state, which zone 2006-11-21 looks a conversation up in, what
  CCharacterBehaviour 12 names, the outcome of an empty template name, or, in the template loading, that while a
  template stream loads an entity whose class equals the template's base class takes the template's record (no record
  uses that sentence). The conversation rule 12 is from the
  conversation reading, marked as its readers read it. The model rule is from an earlier reading of the 2007-1-31
  program, confirmed by a second reader. A record prints every row of a rule's marks in its parenthesis, for example
  `rule Q4s (read by both readers in the 2007-1-31 program; the moments it is sent: read by one reader)`.

  | Id | Rule | Mark | Builds read | What stays unread |
  | --- | --- | --- | --- | --- |
  | rule Q1a | A spawner's character is made from its template: the template's own readers run as the character is made, then the spawner's whole block and the template's are read into it by the same readers, each finding its section by class name, so the spawner's commands become the character's. Where one reader writes a field from both blocks, the spawner's value is written last; that is not true across readers. Before the character is made, a test on the template's data can stop the creation; what it tests is not read. A template loaded ahead of its use is parsed without making a character. | read by both readers in 2007-1-31 (the last sentence: read by one reader; the test on the template's data and "not across readers": read by one reader); the same order of reads with the spawner's kept block in 2007-4-27 and 2006-11-21: read by both readers | 2007-1-31; the same order in 2007-4-27 and 2006-11-21 | what the test on the template's data checks; June's creation |
  | rule Q1b | The character's conversation name is `CGenericSpawner` 15 (2007-4-27: 7; 2006-11-21: 1) and the names it listens for are 17 to 24 (2007-4-27: 9 to 16); in 2006-11-21, `CGenericSpawner` 2 is a name it listens for. | 2007-1-31: read by both readers; 2007-4-27: 9 to 16 and 7 read by one reader; 2006-11-21: read by one reader | 2007-1-31, 2007-4-27, 2006-11-21 | - |
  | rule Q3 | `CGenericSpawner` 0 names the template, compared exactly (case-sensitive); each template is loaded once and shared by every spawner naming it while a zone that needs it is cached. | read by both readers (in 2007-4-27, that command 0 is kept as the name: read by one reader) | 2007-1-31; in 2007-4-27 only that command 0 is kept as the name | how the pack member is opened by that name |
  | rule Q3e | An empty `CGenericSpawner` 0 keeps no name, and such a spawner loads no template. | read by both readers | 2007-1-31 | what happens if it is triggered anyway |
  | rule Q4 | A spawner listens for the messages named by its `CBaseSpawner` 0 to 3: 0 pauses it (when not paused), 1 resumes it (when paused), 2 triggers it, 3 resets its count and also cancels a running wait. On its trigger it waits `CBaseSpawner` 6 seconds (0 or less: no wait) and then creates; a trigger during that wait is ignored. A trigger while paused is kept as pending (a second one is ignored) and is acted on at resume only when `CBaseSpawner` 9 is not zero; otherwise it stays pending. `CBaseSpawner` 8 is a group number whose group, if one exists, may refuse. A zone sends `ZoneActivate` as it goes live, and every resident spawner hears it, whatever its zone. | read by both readers (the conditions of 0 and 1, the second pending trigger ignored, a pending trigger kept when 9 is zero, 3 cancelling a running wait: read by one reader) | 2007-1-31 | the other builds' spawner readers |
  | rule Q4s | `CBaseSpawner` 11 is the message the created character sends when it begins dying, and 12 the one it sends when it has died, together with the game's enemy-died statistics message. | the sending: read by both readers; the moments it is sent: read by one reader | 2007-1-31 | - |
  | rule Q5 | Each time it acts, a spawner whose count since its last reset is below `CBaseSpawner` 4 makes one character for each entity of its template, unless its group refuses (when paused it only marks the trigger pending). Every template a placed spawner names holds one entity. | read by both readers | 2007-1-31 | how many are made depends on play |
  | rule Q5d | `CGenericSpawner` 1 is a name the created character listens for; on it the character asks for its state 5. | read by one reader | 2007-4-27 | what state 5 does (that it removes the character is inferred) |
  | rule Q6 | The pairs are an item name and a count; the template's `CEnemyBehaviourLoot` pairs, then the spawner's `CLootableSpawner` pairs, go into the created character's own item list by name; a count of 0 counts as 1; `<None>` is skipped; if `CLootableSpawner` 12 is not zero, the spawner's pair k replaces the template's pair k. Last, the list is cut to a maximum set by the character's loot kind; the character holds the items. | pairs, counts, `<None>`, replace: read by both readers; the cut and that the character holds the items: read by one reader | 2007-1-31 | how the player gets the items; the maximum of each loot kind |
  | rule Q7 | A listener slot's text is split at its first space and the character listens for the part before it; when that message arrives, the state number used is the sender's, and the slot's own number is not used. | read by both readers | 2007-1-31 | 2007-4-27's split |
  | rule Q8 | The created character's name key is the template's `CEnemyBehaviourLoot` 1, replaced by the spawner's `CLootableSpawner` 1 when that text is not empty; with neither, `psp_name_character`. The game fetches that key in the player's HUD code and for the "unconscious" message and shows its string there. | the order of keys: read by both readers; where the game fetches and shows it: read by one reader | 2007-1-31 | the talk menu; the HUD draw itself; which character the HUD shows; the name key of a template entity of another class |
  | rule Q10 | Every `CGenericSpawner` command is the created character's data; 1 turns its movement off and 2 on; 16 is a message on which it opens its conversation when its conversation's state allows; 25 is a text it keeps and 30 a sound effect name. | 2007-1-31: read by both readers; 2007-4-27: 8 read by both readers, 9 to 16, 34, 1 and 7 read by one reader | 2007-1-31; in 2007-4-27 only that 1, 8, 9 to 16 and 34 are names the character listens for and 7 its conversation name | the effect of 3 to 9; 2006-11-21 |
  | rule Q15 | Outside the placed spawners the template loader is called for `CPlayerBehaviour.Oblivion`, `CHellBike`, `CContainerBehaviour.ClothSack` (five places), `CContainerBehaviour.Goodies`, `Goodies2` and `Goodies3` (one place, in turn) and `CEnemyBehaviourLoot.PaperDoll` (the paper doll menu). | read by both readers | 2007-1-31 | which spawner classes the first two callers are |
  | conversation rule 12 | A character listens to up to 8 names; on one, the number a sender's message carries becomes its conversation's current State. | read by both readers (2007-1-31), read by one reader (2007-4-27) | 2007-1-31, 2007-4-27; 2006-11-21's program has no such writer | - |
  | the model rule | A body is the base attach's clone of the entity's first CLUMP attachment. | read by both readers | 2007-1-31 | - |

  Two measured facts beside the rules: 2007-4-27 `CGenericSpawner` 34 holds an empty text on all 36 spawners; the
  second reading reads it as a listened name, so nothing is registered. `CPlayerBehaviour.Oblivion` holds 9 to 12
  entities and is not loaded by a placed spawner; every template a placed spawner names holds one. Builds 2007-1-11,
  2007-2-1 and 2006-6-9 were not read; their records state stored values only, and those of 2007-1-11 and 2007-2-1
  say that they hold the 2007-1-31 layout SPAWN_G36 (Measured: every named field equal on 492 of 492 spawners).
- **Bodies and heads** (`OblivionPspSpareParts`, `OblivionPspActorBody`; measured over the six builds by
  `TestOutput/mobile-20261111/PSP-ACTORS/measure/psp_actors_p15.py`, results in `survey/RESULT.md`; the program reading
  is `TestOutput/matrix-plan-20261116/PSP-PROGRAM-READS/actors/READ.md` section Q12, confirmed in
  `actors-verify/VERIFY.md` item 4).
  - A spare-part set is a member holding an entity of class `cSpareParts`; that entity's `cSpareParts` 0 text is the
    set's name, and it attaches every resource of its member but the texture dictionary. 2007-1-31: Heads (set Head),
    Body, Body2, Armour, BipedArmour, Weapons, Effects2 (set Effects). Only 2007-4-27 stores one name twice (Biped,
    members Biped and Demo3_Anticlere_1a). Every such member opens with a class registry, so the actor reader reads it.
  - `CCharacterBehaviour` 10 names the head part (set Head), 11 the body part (set Body, else Body2), 12 a set kept as
    stored (that it is the animation set is Inferred). 2006-11-21 stores head 11 and body 12 and no set; June stores
    none. Read in the 2007-1-31 program only: both names are upper-cased (a to z) and compared by hash alone.
  - Measured: from 2006-11-21 to 2007-2-1 every stored head and body name equals the wrapper name of exactly one CLUMP
    of the pack, in its set, and of no other resource; an authoring path never matches (it is the GUID). No template
    with a CLUMP of its own names a body. 2007-4-27 names GuardHead, MageHead, Prison_Guard, Rhalta_Mage_Body and
    Zurul_Body, which its pack does not hold.
  - The body is the template's own CLUMP (the model rule), else the named part; an RWS is never a body. The head is
    attached at the body's node 9999 (0x270F) as an equipped model (Read). In all 55 pairs of a
    body and the head it names (19 in 2006-11-21, 12 in each build from 2007-1-11 to 2007-2-1) both have a 30-node
    skeleton with root 10000, with the same node ids in all but two (2006-11-21 GPersonGuard and PG2),
    and the head is stored at the body's head height (Measured, P3), so the preview scene
    (`OblivionPspActorPreviewSource`) hangs both from the body's skeleton. A head's bone matrices equal the body's in
    all but those two, whose head has the same bone tree with its bones turned otherwise: there the head follows the
    body's bones from where it is stored, and the scene says so. How the game poses that head is not read. A body that names a head needs it: 2007-1-31's MVillager stops at the collar, and the helmets of
    GCityGuard and PrisonGuard are empty (looked at in exported models, 2026-12-21). A spawner's own head and body
    (`CGenericSpawner` 26 and 27 in 2007-1-31, its body looked up in set Body only) are not applied: no
    retail spawner names one (Measured: empty on all 492 spawners of each of 2007-1-11, 2007-1-31 and 2007-2-1, and
    17 and 18 on all 36 of 2007-4-27).
  - OPTM fields, each only when it holds something: `ActorBody` (the model's address), `ActorBodySource` (`own model`
    or the set), `ActorBodyPart`, `ActorHead`, `ActorHeadPart`, `ActorAnimationSet`, `ActorAnimationMember` (that set's
    member), `ActorMember` (the template's member as stored), `ActorBodyUnavailable` (why there is none). The Actors list (`OblivionPspActors`) and `classic actors export` list each OPTM that has `ActorBody` or
    `ActorBodyUnavailable` as a character, without a picture.
- **Skeletons, skins and clips** (Measured on all six builds, 467 skins and 3,032 clips:
  `TestOutput/mobile-20261111/PSP-ACTORS/stage2`; little-endian; readers `OblivionPspSkeleton`, `OblivionPspSkin`,
  `OblivionPspClip`, `OblivionPspStateList`):
  - Hierarchy, frame plugin 0x11E: i32 0x100, node id, node count; with nodes, i32 flags, i32 key size, then id, index
    and flags a node. Flag 2 keeps the parent, flag 1 returns to the one kept last. The parents equal the frame tree's.
  - Skin, geometry plugin 0x116: u8 bones, used bones, most weights, pad; the used bones; 4 u8 indices and 4 f32
    weights a vertex; a 4 x 4 matrix a bone (row vectors); 12 bytes not read. ⚠ The matrices' fourth column is stored
    as other words: set it to 0, 0, 0, 1.
  - Clip, `rwID_HANIMANIMATION`, chunk 0x1B: i32 0x100, scheme 1, frame count, flags, f32 seconds; 36 bytes a frame:
    time, quaternion x y z w, translation, the byte offset of the node's previous frame. The first frames are one a node
    in hierarchy order. ⚠ The quaternion is used as stored with row vectors; conjugated, every pose breaks.
  - State list, `rwID_STATETRANSITION`, chunk 0xC01: only the first state is read, its name at 0x24 and its clip's at
    0x50. In all 168 characters with a list that state's name begins with Idle.
  - A character plays its own member's clips, else those of the set index 12 names; a clip fits a body with the same
    node count. Characters with a body that have one: 3 of 3 (2006-6-9), 36 of 39 (2006-11-21), 33 of 33 (2007-1-11 to
    2007-2-1), 17 of 20 (2007-4-27). The clip the first state names is missing for CovenM (2007-1-11 to 2007-2-1) and
    for GiantRat and Scamp (2007-4-27): the scene then states its own choice.
  - Inferred: the game starts in the list's first state, and its skin blends linearly. Not read: which clips repeat
    (the viewer repeats all), the other states and their transitions, and CharacterBehaviour's scale command.
  - A character is stored facing away from where the viewer's camera starts, so the Actors view turns it half around.
- **Cost**: each `stats`, `list`, `show` and `diff` on a build also reads every template member and every member that
  opens with a class registry whole once, after the string databases and their name scan.
  Nobody has looked at the records in the app.

## Oblivion PSP: items, rules and icons (rwID_ITEMS, rwID_RULES, rwID_ICONS)

- **Container** (Measured on five builds; little-endian): the block container of the conversation and quest
  resources, one resource of each type per build in GlobalStream (June 2006 has none; 2006-11-21 has no icons); the
  wrapper's length word equals L on all 14. Type words 0x1101 items, 0x1104 rules, 0x1400 icons. Type header 8 bytes:
  a u16 count, two unwritten bytes (0xCD), the array pointer (its pair targets block offset 8); then one record array
  and the pool of C strings to the block's end, tiled exactly. Every pointer field has a pair, null ones included.
- **Items**: 212-byte records in the 2007 builds, 176-byte in 2006-11-21, told apart by the pairs (one at block
  offset 0xCC, record 0's first rule string, or one at 0xA8), never by the build. Fields: name, class, category
  (each a u32 hash and 32 bytes of text), asset string, icon name, element name (212 only), five u16, two 0xCD, three
  rule strings, a u32 that is 0 or 1. 298 / 277 / 277 / 277 / 300 items from 2006-11-21 to 2007-4-27. Every hashed
  name stores the add fold of its name's bytes (h x 33 + byte, top bit cleared), 0 for an empty name, and every name
  buffer is zero filled after the name.
- **Rules and icons**: 40-byte records, a hashed name and one string (a rule's text; an icon's picture name); the two
  layouts are equal and only the type word tells them apart. 179 rules in every build, 165 named
  RM_UR_<rank>_<action>; 94 icons in the 2007-1 and 2007-2 builds (ICON_SCROLL twice), 139 in 2007-4-27 (ICON_SCROLL,
  ICON_POTION and ICON_LOCKPICK twice); both records of a repeated name are kept.
- **What the program does with them** (the boot programs read by two readers, VERIFY marks; each clause names the
  builds it was read for; 2007-1-11 and 2007-2-1 were not read): class and category are compared by their stored hash
  only (2007-1-31; the use order also 2007-4-27); an item is found by its name hash from index 1 and addressed by its
  array index (2007-1-31); the five numbers are read as unsigned 16-bit numbers, weight, price, damage, armour rating
  and level needed (2007-1-31; the level test also 2007-4-27 and 2006-11-21); with a shield held, the shield's armour
  value when its wearer takes damage is the worn armour's (2007-1-31); the shown name is the string under the fold of
  the asset string as stored (2007-1-31, 2007-4-27, 2006-11-21); an icon name resolves to the first icon record from
  index 1 with its hash (2007-1-31, 2007-4-27). No reader of the element name or of the last word was found in the item code
  searched (both readers).
- Readers `OblivionPspItemReader`, `OblivionPspRuleReader`, `OblivionPspIconReader` (`b80d9f304`; the rule and icon
  readers share one walker, `OblivionPspNamedTextTable`, and the item reader uses its header, name and string parts):
  they refuse what does not tile or does not name exactly the layout's pointer fields; stored values outside the
  measured ones are findings, never refusals or repairs. Synthetic controls: 17 wrong item tables and 9 wrong rule or
  icon tables are refused, 19 and 8 tables whose neighboring fields or edge values differ are read with the written
  values.
- **Records** (`b80d9f304`, `OblivionPspItemRecords`): one `OPIT` per item (domain 0x73), then one `OPRU` per rule
  (0x74), then one `OPIC` per icon record (0x75), after the OPAK, OPST, OPTM and OPAC records. Index
  `ClassicNameHash.Of(name, 24)`, of `NAME#k` for the k-th record of an icon name the table holds again (so
  ICON_SCROLL's second record is OPIC 0x7572DC17 beside 0x754288D6); two names of one index throw, never renumbered
  (none in five builds). EditorIDs `Item_`, `Rule_`, `Icon_` and the name (`__k` for a repeated icon name); one held
  by another record of the load, ignoring case, becomes the prefix and the six hex digits of the index, with
  `EditorIdNote`: in 2006-11-21 the item ELVEN_LONGSWORD is `Item_A54204`, as the string record `item_elven_longsword`
  holds that EditorID, ignoring case. `diff` pairs items by name: 277 of 277 between 2007-1-31 and 2007-2-1, 275
  between 2007-2-1 and 2007-4-27 (2 removed, 25 added). The first table of each type that reads makes the records; a
  later one is named in the OPAK field and makes none (retail packs hold one of each).
- **OPIT fields**: up front `ShownName` (where read, the text the game shows: the string under the signed add fold of
  the asset string as stored, case kept; 281 of 299 items in 2007-4-27, 275 of 276 in 2007-1-31, 296 of 297 in
  2006-11-21 (2007-1-11 and 2007-2-1: the same texts by BMT's key rule, their programs not read); the game's NO STRING,
  NULL STRING and ZERO STRING where read), `Kind` (class and category), `Numbers` (weight, price, damage, armor rating,
  level needed: BMT's labels, the meanings read for 2007-1-31), `HowToRead`; then `Rules`, `Basis`, `InGame` (the
  inventory group, what using it does, the level test, the strike or shot, the cast, the armor and shield rules, each
  where read), `Icon` (the first icon record from index 1 with the item's stored icon hash: 296 of 299 items in
  2007-4-27, 276 of 276 in 2007-1-11, 2007-1-31 and 2007-2-1), `RuleTexts`, `Name`, `Index`, `Asset` (with its string
  record), `Element`, `Tail`, `Fill`, `Resource`, `ValueFindings`, `ContentNotes`, `EditorIdNote` (each when any).
  FULL: the shown text, else `[NAME]`.
- **OPRU fields**: `Text`, `HowToRead`, `Rules`, `Basis`, `ChosenWhen` (the rank and action of a ranked name, with the
  skill range where read), `Name`, `Index`, `Resource`. **OPIC fields**: `Picture`, `UsedBy` (how many items take it,
  or name it where the lookup was not read), `HowToRead`, `Rules`, `Basis`, `Items`, `Lookup`, `PictureRule`, `Name`,
  `Index`, `Resource`, `ContentNotes`. **OPAK**: the member holding the tables gains `ItemTable`, `RuleTable` and
  `IconTable`, one line per resource (read, refused, or read without records). Every multi-line field holds at most
  65,536 characters, past that one sentence, and the OPAK field names the record.
- **The rules a record cites.** Two readings of the boot programs, each checked by a second reader: one of 2007-1-31
  (with parts of 2007-4-27 and 2006-11-21), and one of 2007-4-27 and 2006-11-21 made on November 17, 2026. A rule or
  part both readers read is marked "read by both readers"; a part only one of them read is marked "read by one reader".
  The second reader of the later reading found that the picture name is cut at its LAST '.', not the first as both
  readers of the first reading had said; on the data no picture name holds a '.'. A rule is used only where its build
  was read and the item table is the layout its offsets belong to (212-byte for 2007-1-31 and 2007-4-27, 176-byte for
  2006-11-21); every other build's records state stored values and "not read for this build". 2007-1-11 and 2007-2-1
  hold the same items, rules and icons, with the same stored values, as 2007-1-31 (Measured); their programs were not
  read.

  | Id | Rule | 2006-11-21 | 2007-1-31 | 2007-4-27 |
  | --- | --- | --- | --- | --- |
  | item rule 1 | The shown name is the text under the key of the asset string as stored: each byte as a signed number added to the value times 33, the low 31 bits kept; case kept. | both | both | both |
  | item rule 2 | No text under the key: NO STRING; a missing asset string: NULL STRING, an empty one: ZERO STRING (2007-1-31, 2007-4-27; 2006-11-21 has no such test). | both | both | both |
  | item rule 3 | 2007-4-27: the program reads journaldata.xml into entries of the hashed ITEMNAME, the hashed ITEMDESC and the ICONTEX (0x6C bytes, at +0, +0x24 and +0x48; STYLE and TYPE are not among the three; what the program does with them is not read); its description handler takes an entry whose name hash equals the hash it is given and shows the text under the entry's description key, or NO STRING; that it is given an item's name hash is inferred from the 2007-1-31 handler of the same shape. | - | - | one |
  | item rule 4 | 2007-1-31: the five numbers are unsigned 16-bit: weight, price (scaled in shops), damage, armor rating, level needed, and an armor of weight 126 or more runs RM_UR_HEAVY_ARMOUR_TAKE_DMG when its wearer takes damage, a lighter one RM_UR_LIGHT_ARMOUR_TAKE_DMG; all three: an item is used from the inventory only at a player level of at least the fifth number, read as unsigned. | both (level test) | both | both (level test) |
  | item rule 5 | With a shield held, the shield's armor rating when its wearer takes damage is the worn armor's. | - | both | - |
  | item rule 6 | Class and category are compared by their stored hash only; using an item takes the first that holds: POTIONS or INGREDIENTS (consume one, run rule text 3), AMMO (ammo slot), WEAPONS (weapon slot), MISC named TORCH (weapon slot), APPAREL with SHIELD or ARMOUR (their slots); 2007-1-31 also: the magic classes (the spell slot's setter, which tests SELFMAGIC or TARGETMAGIC), else nothing; a shield only beside a one-handed weapon; a two-handed or bow weapon empties the shield slot; a cast runs the school's CAST rule. 2007-4-27: the order of the tests and rule text 3 on use, not what each other test does. | - | both | both (the order of the tests to ARMOUR) |
  | the tab rule | The inventory lists an item in the group of its category: WEAPONS; APPAREL; INGREDIENTS and POTIONS; BOOKS, KEYS, STONES and MISC; the six schools (spells); any other category never. 2007-1-31: every spell list compares the category only, and GOLDCOIN is listed only when two menu settings allow it. 2007-4-27: a spell-school item only with class TARGETMAGIC, TOUCHMAGIC or SELFMAGIC, and GOLDCOIN only when a flag the menu's own data sets is on. | - | both (every spell list, the coins: one) | both (the flag's writer: one) |
  | the strike rule | A strike runs the weapon's rule text 3, then by class a BLADE_HIT, BLUNT_HIT or UNARMED_HIT rule (blade, blunt, hand2hand skill), or its STLTH_ twin when a test of the striker says so; a bow's projectile runs its own rule text 3, then MARKSMAN_HIT on the marksman skill. | both (no bow; the stealth test: one) | both (strike; the bow's rule text 3); one (the bow's MARKSMAN_HIT) | both |
  | item rule 7 | Rule text 1 runs on entering a slot, 2 on leaving it, 3 on use, strike, bow hit and cast; missing or shorter than 3 characters: nothing; RM_ names a rule. | both (slots) | both | both (slots, use, the RM_ test); one (the missing or short text test) |
  | item rule 8 | A ranked rule is RM_UR_<rank>_<action> from 33 actions by 5 ranks: skill 1 to 4 NOVICE, 5 to 9 APPRNT, 10 to 14 JRNYMN, 15 to 19 EXPERT, 20 MASTER, else RM_UR_NULL. | - | both | both (strike, bow); one (block) |
  | the 2006-11-21 rank rule | The skill divided by 25, truncated, picks the rank, no bound: 0 to 24 NOVICE ... 100 to 124 MASTER; a skill of 125 or more is past the five ranks of its action (the ranges are arithmetic on the division). | both (strike) | - | - |
  | item rule 9 | An item is addressed by its array index and found by name hash from index 1. | - | both | - |
  | item rule 11 | An item's icon is the first icon record from index 1 with the stored hash of its icon name (a hash of 0 finds nothing, 2007-4-27); with no record the game reads a picture name from address 0; the picture name, cut at its last '.', is matched with case kept against the loaded textures. | - | both (the address 0 read and the last '.': one) | both (the address 0 read and the last '.': one) |
  | the 2006-11-21 icon rule | No icon table: the program looks icon names up in a table of 51 of its own. | one | - | - |
  | item rule 12 | No reader of the element name or of the last word was found in the item code searched. | both | both | both |

  Not read anywhere: what the parser does with a rule text it cannot parse (`<enter rule>`); what the 2006-11-21 rule
  runner does with a missing, short or RM_ text (so a 2006-11-21 record states such a text and no outcome); what the
  game does after reading a picture name from address 0, and what it draws when no texture is found; how the inventory
  groups appear on screen; which menus set the GOLDCOIN flag (2007-4-27) and what the two 2007-1-31 settings are; what
  the striker's test tests; what each 2007-4-27 use test past rule text 3 does, the use order past ARMOUR and the cast
  in 2007-4-27; what the 2007-1-31 spell slot does with a TOUCHMAGIC item; whether a projectile can be held; what
  opens the 2007-4-27 description handler and whether it is given an item (inferred), which of two journal entries of
  one name it takes, and what the program does with ICONTEX, STYLE, TYPE and an empty description name. Where a
  reading and a measurement of the data differ, a record states the measurement and no rule (no such case was found
  for these rules).
- **The journal member (2007-4-27)** (`b80d9f304`, `OblivionPspJournalReader`, `OblivionPspJournalSource`,
  `OblivionPspJournalRecords`): the plain ASCII member `journaldata.xml` (record 72, 22,403 bytes, 666 line ends, all
  CR LF, tab indented; no other build holds it, Measured on all six by the directory and by a byte search of each
  pack), a root `JOURNALDATA` of 95 `JOURNALITEM` entries, neither with an attribute. Each entry holds five empty child
  elements, always in the order `ITEMNAME`, `ITEMDESC`, `ICONTEX`, `TYPE`, `STYLE`, each with one attribute: `name`,
  `string`, `texture`, `type` and `type`. Every value is letters, digits and `_`, at most 30 characters; ICONTEX is empty
  in 14 entries; TYPE holds 2 values (eDescriptorTypeItem 20, eDescriptorTypeSkill 75), STYLE 3. The block resource
  scan skips the member (its first word is no chunk). The reader takes exactly that shape and refuses anything else
  with one sentence: a byte of 0x80 or more, a control byte, any `&`, a comment or other node, another root, element,
  attribute count, attribute name or field order, a field twice or missing, a value over 31 characters or holding
  anything but letters, digits and `_`, an empty ITEMNAME, more than 4,096 entries, more than 1 MiB (checked on the
  archive record's size before the read). Two members of the name are both left unread. Records: one `OPJE` per entry
  (domain 0x6D, index `ClassicNameHash.Of` of the ITEMNAME, `#k` after a repeat; EditorID `Journal_` and the name), up
  front `Text` (the read database's text under the fold of ITEMDESC: 50 texts, 39 empty, 6 without a key) and `Item`
  (the items whose stored name hash is the fold of ITEMNAME, BMT's join: 19 entries name one, each a different item, 76
  none), then `HowToRead`, `Rules`, `Basis`, `Name`, `DescriptionKey`, `IconName` (BMT's join to the icon records by
  stored name: 47 name one, 34 none), `Type`, `Style`, `Index`, `Resource`, `ContentNotes` (two entries of one name),
  `EditorIdNote`. 89 of the 95 description folds are keys of the read database, so the fold is the data's key rule;
  how the program hashes these names is not read. An item an entry names gains `Description` up front, after
  `Numbers` (in 2007-4-27: 13 texts and 6 items whose entry's key no text has); an item no entry names has none, and
  so has every item of the other builds. The member's OPAK record gains `Journal`. Nobody has looked at these records
  in the app.
- **Cost**: each `stats`, `list`, `show` and `diff` on a build also reads every member that opens with a class
  registry or a named resource whole once more, for the block resources (the largest kept payload is 81,837 bytes),
  and in 2007-4-27 the 22,403-byte journal member once.
  Nobody has looked at the records in the app.
