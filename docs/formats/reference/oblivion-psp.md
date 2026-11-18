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
  file once (13 to 216 MB; out of a `.chd` it is decompressed). `diff` takes two files (each build's GR.ARC or its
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
  both, 2007-4-27). Which of +0xC0 and +0xC4 is the done and which the failed
  name is Inferred from the stored texts (`_Done`, `FAILED`). Stage, Stage list and Objective are the study's names;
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
- Nothing is visible in the app yet: the conversation and quest readers and their records build on this.
