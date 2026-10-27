# Oblivion PSP texture binding, read from the boot executables (2026-10-26)

**Sources.**
- **Investigator:** `TestOutput/psp-2006-11-21-textures-20261026/re/` (report, `scripts/`, `out/`; `out/address_map.tsv` lists every address cited).
- **Binding verifier:** `TestOutput/psp-2006-11-21-textures-20261026/verify/`. All 20 investigator claims CONFIRMED (C4, C13 and C18 refined), none refuted, and eight new claims V1 to V8, each with its own scripts, emulations and listings. Only its CONFIRMED claims are facts here; where the investigator and the verifier differ, the verifier is binding.
- **Design:** `TestOutput/psp-2006-11-21-textures-20261026/DESIGN.md`, with its own measurements D1 to D9 over the six `GR.ARC` packs (`design/scripts/dpk.py`, `design/out/`), and its review (`review/`).
- **Labels:** [READ] disassembly read, addresses given; [EMULATED] a unicorn run of the game's code, inputs and outputs given; [MEASURED] counted from the packs; [INFERRED]; "Assumed" marks a rule BMT states without a read; [OPEN].
- Addresses are 2006-11-21 (`PSP_GAME/SYSDIR/EBOOT.BIN`) unless 2007-1-11 (`PSP_GAME/SYSDIR/BOOT.BIN`) is named. The two boot images are SHA-256 78796a01...f0eb and b5c2a829...6d06 (D6).

**Verdict.** A world or placed material binds its texture once, when its stream is read, through RenderWare's default find with no current dictionary set: every LIVE texture dictionary newest first, names compared with ASCII a..z folded, the first match; inside a dictionary the last stored raster first. When a zone's stream is read, the live dictionaries are the zone's own, any still-referenced non-zone stream loaded after the boot streams, the persistent boot streams and G; every other zone was released and purged first. So 2006-11-21 binds 50 of the 1,483 render-world references its zones do not hold to the persistent stream Body and leaves 1,433 untextured, exactly as the game draws them; 2007-1-11 binds its 30 to Body. BMT implements the rule for those two builds (`Core/Worlds/OblivionPsp/OblivionPspTextureChain`, `-PersistentStreams`, `-ZoneTextures`) and keeps the own-entry rule for the four builds whose persistent stream lists are not read.

## 1. The find [READ, EMULATED]

| Step | 2006-11-21 | 2007-1-11 | Claims |
|---|---|---|---|
| Default find: the current dictionary only when one is set, else the global list from its head (dictionary = link - 0x10), first non-NULL match | 0x20B390 | 0x218370 | C1, C2 |
| FindNamedTexture walks one dictionary's list from its head (texture = link - 8, name at +0x10) | 0x20BB60 | 0x218B40 | C1 |
| Name compare: signed bytes, 0x61..0x7A folded on both sides; Latin-1 is not folded | 0x20B304 | 0x2182E4 | C1, C2 |
| No game code replaces the find or read callback (the module open alone installs them) | 0x20D1E0 / 0x20D1EC | 0x21A1C0 / 0x21A1CC | C3 |
| The dictionary loader (handler A) sets the current dictionary to NULL after every dictionary it loads | 0xAD578 in 0xAD520 | 0xB3B54 in 0xB3AFC | C4 |
| Create links each new dictionary at the HEAD of the global list: the walk is newest first | 0x20B61C | 0x2185FC | C5 |
| AddTexture inserts at the head and the stream read adds in stored order: the LAST stored raster comes first | 0x20BAE8 (0x20333C) | 0x218AC8 | V4 |
| A miss: an image-file read by name is tried, error 0x16, NULL; the material keeps a NULL texture and the immediate path draws it with texturing off, untextured | 0x20BC98, 0x1CEB4C, 0x1DD4E8 | | C14 |
| Nothing rebinds a material after its stream read | | | V7 |

The 2006-11-21 find, FindNamed, compare, loader and immediate path are masked-identical to the accepted 2007-1-31 code (0x218E6C, 0x21963C, 0x218DE0, 0xB5B50 with A10's 0xB5BA8, 0x1EAFC4; V8).

Controls the verifier scored on the game's own code (V-E1): oldest first binds Heads' warrior01 (the game binds Body's); own-entry only and current-restricted bind nothing; an exact compare misses 'WARRIOR01'.

## 2. What is live when a zone's stream is read [READ, EMULATED, MEASURED]

- **The zone's own dictionary.** Every world-bearing entry holds exactly one, stored before its first world (61 of 61, 71 of 71); in between sit only audio and conversation resources, whose creates reach no dictionary creator (C13). So it heads the walk.
- **Still-referenced non-zone streams loaded after the boot streams** (class templates such as `CEnemyBehaviourLoot.*`, UI streams). Which ones are live is [OPEN] (a zone's class streams are released by its cleanup, read but not emulated). BMT does not search them. In the two read packs no world result depends on them: the names the chain leaves unbound are held only by zones (D3), and the one class stream holding a bound world name, `CEnemyBehaviourLoot.MythicDawn2`, decodes the warrior rasters exactly as Body does (C18, D4).
- **The persistent boot streams**, loaded once at init and marked +0x3C = 1; no play-time release path reaches a marked stream (C11): 2006-11-21 GlobalStream, Heads, Weapons, Effects, Body, Quests (0x141DC0, only caller 0x142354 in init 0x141F50); 2007-1-11 GlobalStream, CharacterCreationStream, Journal, JournalDependant, Heads, Weapons, Effects2, Body, Body2, Armour, BipedArmour, Quests (0x14D80C through 0x14D7E4). Every listed stream ships in its pack with one dictionary.
- **G**, the oldest, created at init before the persistent loads (0xAF7D8) and filled only by ZoneTXD ('%s-%s.txd' for a transition, '%s.txd' otherwise, 0x84E10), which moves every texture of such a file into G (C12). Neither pack nor UMD holds a .txd: G is empty in both builds.

Dictionaries are refcounted resources (LoadAsset 0x179480; a GUID already loaded is reused, refcount + 1) destroyed by the purge at refcount 0 (0x17976C) (C6, C7). Only five functions create a dictionary, and only handler A and an unused SHAREDTEX_REF handler read one from a stream (V1); an asset-group skip exists but no pack holds an `rwID_ASSETGROUPTAG` (V2).

## 3. The zone change [READ, EMULATED]

LoadZone (command 1) is enqueued only by the core 0x85B80, whose single caller, the builder 0x85D40, enqueues UnloadAllZones (3) first; the core then enqueues a purge (8 'PrePurge' when the purge flag is set, else 6 for the current zone when it differs), then 0 (ZoneTXD) and 1; the processor runs the queue in order and stops at a handler that is not ready, so a load never overtakes the unload and purge (C8). Emulated (V-E3): AnticlereOb_2 to GlenpointOb_2 runs 9(3); 3; 6 'AnticlereOb_2'; 0; 1; 5; 10(3); 7; 8 'PostPurge' (C9). 2007-1-11: builder 0x8BE0C, core 0x8BC48, table 0x2C5538; laid out differently, ordered the same. Emulated end to end (V-E2): AnticlereOb_2's world and dictionary are released to refcount 0 and purged; with GlenpointOb_2's empty dictionary on top, find('an_wall01') returns NULL and find('warrior01') Body's (C7).

[OPEN] A race not traced: two zone changes built while no zone is current give the second LoadZone no purge after the UnloadAllZones that releases the first.

## 4. Retail results [MEASURED]

Render-world references (BMT's render-world census; the design's D2 reproduces it with its own walker, and the binding split is the verifier's C17):

| Build | References | Own entry | Persistent | Loose | In no live dictionary |
|---|---|---|---|---|---|
| 2006-11-21 | 12,066 | 10,583 | 50 (Body) | 0 | 1,433 |
| 2007-1-11 | 16,356 | 16,326 | 30 (Body) | 0 | 0 |

- 2006-11-21: GlenpointOb_1 30 and Glenpoint_5 20 bind warrior01 to warrior10 to Body's rasters 22, 21, 18, 20, 19, 15, 14, 13, 16, 17, shadowing Heads' copies 27 to 36 (oldest first would bind those). The 1,433 stay untextured: GlenpointOb_2 355, GlenpointOb_3 801 and GlenpointOb_4 265 are AnticlereOb_2/3/4's worlds byte for byte under new GUIDs with EMPTY dictionaries (C16), their rasters held only by AnticlereOb zones, and RhaltaOb_7 names RP_Chain 12 times, which only Rhalta_2 to Rhalta_6 and rhalta_1 hold (six different images). The census's other 2 references are Hub_6's collision world, not drawn.
- 2007-1-11: GlenpointOb_1's 30 bind Body's rasters 9, 8, 5, 7, 6, 2, 1, 0, 3, 4 (no other persistent copy). GlenpointOb_2/3/4 there carry their own 87 / 58 / 82-raster dictionaries.
- The warrior rasters decode identically in Body, Heads and MythicDawn2: only nine per-level dwords at +0x18..+0x58 differ, which BMT does not read (C18). Every one is 64 x 64 indexed-4, word 0x1102, CLUT alpha 255 on every used index, and every world material the tail binds has material alpha 255, so no alpha class and no sampled-level count changes (D2): the bound words go from 10,563 / 6 / 14 / 1,483 unbound to 10,613 / 6 / 14 / 1,433 (2006-11-21) and from 16,288 / 10 / 28 / 30 to 16,318 / 10 / 28 / 0 (2007-1-11).
- Own first matters on Rhalta_6: its own T_NME_Rhalta_Mage_A_01 to _10 equal their Body / Heads copies, so own first and persistent first draw the same image there, and only the binding identity tells them apart (Rhalta_6 raster 56 against Body 62 in 2006-11-21; 58 against 26 in 2007-1-11; D4).
- The image-file fallback cannot hit: no pack entry or UMD file has a base name equal to an unresolved name (C19).

Placed objects (distinct zone, model resource and name keys over the drawn placements; BMT's replica of the placement rule reproduces today's tuples on all six builds, D5):

| Build | CLUMP bound / not | RWS bound / not | Bound through the persistent tail |
|---|---|---|---|
| 2006-11-21 | 216 / 8 | 255 / 12 | SFX_Flame_003 (GlenpointOb_1), SFX_Glow_017 (Hub_7), SFX_Blue_Flame (RhaltaOb_1): Effects 9, 4, 16 |
| 2007-1-11 | 419 / 0 | 307 / 15 | CharTestSix's 37 armor keys: BipedArmour; SFX_Blue_Flame (RhaltaOb_1): Effects2 18 |

- 'Hrud': BipedArmour holds 'hrud' (raster 14, 128 x 64) and 'Hrud' (raster 39, 64 x 128), different images; the last stored, 39, binds (V4, D8). 'boots' binds BipedArmour raster 95 (64 x 64) over the older Armour 'boots' (64 x 128) and Body2 'Boots' (128 x 64).
- Some placed names bound through the tail have other copies (D3, D4): SFX_Glow_017 is also held by the class stream CPlayerBehaviour.Oblivion (raster 25), and SFX_Flame_003 by the older persistent GlobalStream (raster 14); both decode the same as Effects' copy (decode-relevant bytes identical, other header words differ; D4). SFX_Blue_Flame's 23 to 26 CEnemyBehaviourLoot copies differ in 1 to 3 CLUT bytes, and RhaltaOb_1 stores 7 (2006-11-21) / 23 (2007-1-11) CLootableSpawner entities before that RWS; 11 of CharTestSix's 37 armor names have class-stream copies, all different, though no spawner or enemy entity precedes its armor clumps (D7).

## 5. BMT's mapping

- **Recognition** (`OblivionPspPersistentStreamTable`): a pack names its build by the SHA-256 of its directory (`OblivionPspArchive.DirectorySha256`: the header as stored, 16 or 20 bytes, the record table and the name table; payload bytes are not hashed, so a tree and its UMD image agree). The six corpus packs give six distinct values (D1; 2007-1-31 and 2007-2-1 differ by 32 bytes):

| Build | Directory SHA-256 |
|---|---|
| 2006-6-9 | 77c7b95552209fc179c9de1b3b8bcba5ff7e603f7e6a698da62e5013eab4fb46 |
| 2006-11-21 | 4a67f347bd06ba375c0a46057546ceba7f6e5bbba72e9d0a6ddd2c7b9202cb05 |
| 2007-1-11 | bc6061114f414d79e5db1969a8e3b2fd03826005948d46df53fcf35c0e3b4a46 |
| 2007-1-31 | fe13b98a0bb987b07ff4c3aa2d278acba6d2056ed84aba86c4d428a5a13bd8b3 |
| 2007-2-1 | 81bc910a2313d05e482e048a031076d12938f73eb216fb0781fbe5107aa87ad2 |
| 2007-4-27 | c3eee00f1b2eda9f2a7481d3eb67dbe74af67e7f867da1c59dcc0ef96ad4db89 |

  The retail table holds 2006-11-21 and 2007-1-11. Their persistent streams are read once when the catalog is built (`OblivionPspPersistentDictionaries`: 6,455,776 and 11,162,336 bytes read, one entry at a time; 1,944,080 and 3,153,136 bytes of dictionary roots kept for the source's life, D9).
- **The chain** (`OblivionPspTextureChain`), newest first: the zone entry's own `rwID_TEXDICTIONARY` resources, last stored first; for a recognized pack each persistent stream's dictionaries, streams in reverse load order (2006-11-21: Quests, Body, Effects, Weapons, Heads, GlobalStream); then the loose `NAME.txd` entry in the place of G (BMT's June 2006 rule; none ships in the two recognized packs). Within a dictionary its rasters last stored first. The first match binds (`OblivionPspZoneTextures`); there is no ambiguity refusal, which changes no retail result (no retail zone dictionary repeats a folded name). A first match that does not decode leaves the material untextured with a warning, and later matches are never tried.
- **Complete** when the pack is recognized, every dictionary of the walk and every raster name in it reads, and no own dictionary shares its resource GUID with a persistent one (the game would reuse the older resource; never in retail, C16 and V6). Retail: every zone's chain in both recognized packs is complete.
- **Outcomes and diagnostics.** Bound. Unbound, a miss in a complete chain: untextured, as the game draws it, one information diagnostic per name (`bmt.oblivionpsp.world.texture-unbound`, `bmt.oblivionpsp.objects.texture-unbound`) naming the zones that hold it, released and purged before this zone's stream loads. Unresolved, a miss in an unrecognized pack (today's text, word for word, then "; this build's persistent streams are not read (the game also searches them)") or in an incomplete chain (naming the part that does not read): a warning (`texture-unresolved`). Undecodable: a warning. In a recognized pack, a binding found past a part of the walk that does not read carries a warning (`texture-binding-uncertain`), and a pack whose persistent streams do not all read carries one `bmt.oblivionpsp.world.persistent-streams-unread` warning per document. An unrecognized pack's document gains no new diagnostic.
- **Catalog detail and Inspection.** The detail counts the references in the entry, in persistent streams by the stream that binds them ("2 in persistent streams (Body 2)"), in the loose dictionary, and the rest: "in no live dictionary (... names; untextured, as the game draws them)" in a complete chain, "unresolved (... names; drawn untextured)" otherwise (word for word as before in an unrecognized pack; an incomplete read chain names what does not read). The Inspection panel's "Texture binding" property lists the chain in walk order, and the names no dictionary holds appear under "Untextured as in the game" (complete chain) or "Unresolved textures".
- **Native rows.** The render-state row (payload version 2) records the `binding` state, provenance ReverseEngineered for a complete read chain and Assumed otherwise, and a `textureChain` object: read, build, the pack's directory SHA-256, the rule, the source addresses, the dictionaries searched (entry, role, stream, dictionary, rasters, problem), what is not searched, complete, problems; for an unrecognized pack the reason instead. Its approximated `textures/dictionary-binding` row now appears only for a chain that is not complete. The materials rows (payload version 2) append bindingRole, bindingEntry, bindingRaster, shadowed and outcome after index 16; the placed atomic rows (payload version 2) append bindingRole, bindingEntry, bindingRaster and outcome to each material slot; the placed summary's `textures` rule describes the chain (provenance Assumed) and a new approximated `textures/persistent-binding` row counts the placed slots bound to a persistent stream.

## 6. Assumed and open

- **Stated approximation, placed objects** (`textures/persistent-binding`): a placed name bound through the persistent tail assumes that no class or UI stream loaded after the persistent ones holds it, and that no dictionary is created between the zone's own and the model (an entity loading a class stream during the zone's stream read). Exposure: 3 keys in 2006-11-21 and 38 in 2007-1-11 (section 4).
- **Unbound rests on a measurement**, not on a rule BMT applies: BMT does not search the non-zone streams that may be live, and in the two recognized packs none of them holds a name the chain leaves unbound (D3; pinned by `OblivionPspWorldRetailTests.UnboundNames_NoClassOrUiStreamHoldsThem`). A table row may be added only with that measurement for its pack.
- **Assumed:** the pack directory identifies the boot executable (one UMD pairs one executable with one pack); persistent streams are found by name ignoring case (retail names match exactly); the loose `NAME.txd` stands in for G's '%s.txd', and '%s-%s.txd' transitions are not modeled (none ships in the two recognized packs; 2006-6-9 ships them, V5).
- **Unrecognized packs** (2006-6-9, 2007-1-31, 2007-2-1, 2007-4-27): the own entry, then the loose `NAME.txd`, Assumed as before. In 2007-1-31, 2007-2-1 and 2007-4-27 every world reference is held by its own entry, which the game searches first, so no world result there depends on their persistent streams. 2006-6-9 binds all 1,039 of its world references in its loose dictionaries, which stand in for G, the oldest live dictionary: if its executable follows the same rule the game searches them after every persistent stream (V5), so its world result depends on its unread persistent list (Assumed: no persistent stream holds those names; 10 warrior references in 1_2_Crypt are also held by the class stream CEnemyBehaviour.PrisonGuard) and, through the '%s-%s.txd' transitions, on the zone it is entered from. What-if (D3): with 2007-1-11's list, 2007-1-31 and 2007-2-1 would bind CharTestSix's 31 CLUMP keys and SFX_Blue_Flame.
- **Open:** the persistent lists of 2006-6-9, 2007-1-31, 2007-2-1 and 2007-4-27 and 2006-6-9's ZoneTXD transitions (a small follow-up RE); which class and UI streams are live at a zone load, and whether entity creation loads class streams during the zone's stream read; the back-to-back zone-change race (section 3); the nine per-level dwords at +0x18..+0x58; the image-file read paths 0x20AEFC / 0x20C56C and the mounted file systems behind 0x17E674; handler A against C selection by type-name hash (Inferred from C's NULL create, V3); zone cleanup 0x82304 in full.

## 7. Tests

- Synthetic (default suite), each rule against its near miss: `OblivionPspTextureChainTests` (newest first across streams, own first, the ASCII fold and Latin-1, last stored first, other zones never searched, the unrecognized pack's text, incomplete chains and the binding warning, no fall-through past an undecodable binding, the loose dictionary last, the walk's order and the shared-GUID guard), `OblivionPspTextureChainSourceTests` (a synthetic UMD end to end under a table keyed by its own directory, and under the retail table as the gate's near miss, and with a listed stream missing), `OblivionPspArchiveTests` (the directory SHA-256 computed independently from the file's bytes; a payload edit keeps it, a size or name edit changes it), `OblivionPspPlacedObjectRulesTests` (the last stored of two folded names binds; the old refusal is the near miss). The world, materials, placed-objects and disc source tests run on unrecognized packs and keep their expectations, which pins the unrecognized path.
- Bucket B: `OblivionPspArchiveRetailTests` (the six directory hashes; the retail table matches 2006-11-21 and 2007-1-11 only), `OblivionPspWorldRetailTests` (the census with the persistent column, the warrior bindings, Rhalta_6's own-first binding, the unbound names and their holders, and D3 over both packs, its scanned entries, chunk streams, dictionaries and rasters pinned), `OblivionPspWorldMaterialsRetailTests` (the bound words above), `OblivionPspPlacedObjectsRetailTests` (the placed tuples above, 'Hrud', 'boots' and the effect bindings).
