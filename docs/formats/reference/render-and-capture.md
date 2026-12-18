# Render and capture commands

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## Current Fallout 4 and Fallout 76 actor source support

The standalone `render world` source now builds an actor catalog from the physical NPC records in the admitted
master (`CreateStandaloneWorldActors` and `StandaloneFalloutWorldActors`). The same catalog and
`WorldActorSceneSource` feed the Maps 3D view, including its interior-cell selector, and the standalone profiler.
The world CLI still selects exterior worldspace cells; it does not acquire a new interior-cell argument.

Actor composition uses the existing Actors service: an explicit race skeleton, the NPC's baked FaceGen mesh,
and its authored skin and default outfit armatures, in the stored bind pose. This supports the implemented
Fallout human appearance path; it does not imply support for every NPC or creature. Missing or ambiguous source
records/assets, template-derived appearance, leveled outfits, generated inventories and runtime outfit/object
modifications are not substituted with an invented appearance. Animation and runtime state are not simulated,
and this native viewer/capture route does not add an editable actor export. `render npc --gpu` and
`generate-actor-thumbnails` use this same composition service for supported sources.

The catalog preserves each original NPC FormID, source plugin and record offset. Deleted records and identities
shared with another physical record (including an unavailable source-slot alias) are excluded; an unrelated
`0xFF` runtime identity is not treated as a physical alias. Appearance records are decoded lazily from that
source. A changed file or mismatching record header fails decoding and requires reopening the source.

Fallout 4 and Fallout 76 world capture still require a standalone PC full master with no dependencies; explicit
`--load-order` remains unsupported. `render world-terrain` remains terrain-only. Fallout 76 `render world` still
uses the fitted orthographic camera and neutral lighting and refuses water, atmosphere/time-of-day and non-neutral
image-space options. The historical capture measurements below predate this actor integration and do not validate it.

## Notes that followed `render npc` in the command list

```text
render npc <meshes-bsa> --esm <e> -o <dir>  # Actor sprites, the complete actor (--head-only: the legacy head);
                                            #   auto-detects texture BSAs; --npc/--npc-file select actors
                                            #   --dmp <dump>: runtime FaceGen + weapon state
                                            #   --dmp-equip: + worn armor from runtime biped slots
                                            #   (player = --npc 0x14; any loaded actor works)
                                            #   ⚑ --gpu on Skyrim (original release), Oblivion, Fallout 3 or New Vegas is
                                            #   NATIVE capture (`941dfd028`, `184e5364e`; NpcNativeCapture12; Windows build
                                            #   only, the portable CLI throws PlatformNotSupportedException): the live
                                            #   viewer renderer, windowless, one transparent N x N PNG an actor (--size
                                            #   1..4096) in the viewer's camera, materials and lighting; NPCs of all four,
                                            #   creatures of Oblivion and New Vegas only (a batch selecting another kind is
                                            #   refused whole). ⚠ It REFUSES, never ignores, every sprite-only option
                                            #   (NpcNativeCapturePolicy), and for a creature --head-only, --no-egm and
                                            #   --no-egt. Without --gpu, or in another game, the sprite path (D3D12 when a
                                            #   device exists, else CPU). --portrait (native only; not with --head-only or
                                            #   --glb): head and shoulders 15 deg off the actor's +Y front, facing
                                            #   image-right, on the NPC Head/Neck/Spine2 rig (Skyrim) or the Bip01
                                            #   Head/Neck1/Neck/Spine2 rig (BethesdaActorPortraitPolicy); ⚠ Oblivion
                                            #   headwear joins the head by TES4 BMDT bits 0/1 (Head, Hair) only: Fallout's
                                            #   other headwear bits are TES4's weapon, back weapon, side weapon and torch
                                            #   slots. A creature or an ambiguous rig keeps the full-body frame; a Skyrim
                                            #   scene in an HKX or initial pose with no portrait bounds is refused.
                                            #   --havok-animation <hkx> --havok-skeleton <hkx> [--animation-time s]: one
                                            #   explicit original Skyrim HKX sample (virtual paths in the mesh archives,
                                            #   nothing inferred; s finite, >= 0 and inside the clip, default 0).
                                            #   --animation-step <s> (repeated; `54fd705f2`): replays the initial pose's
                                            #   authored neutral playback by those update deltas instead (each finite and
                                            #   >= 0, at most 100,000; a history reaching the first clip event refuses, and
                                            #   so does a withheld playback: no static substitute). Each needs --gpu and a
                                            #   complete original Skyrim NPC (creatures and other games refused), not with
                                            #   the other, --cpu, --head-only, --bind-pose, --anim or --glb. Without either
                                            #   a Skyrim actor stands in its initial pose (Original Skyrim actor pose, DO
                                            #   NOT RE-INVESTIGATE).
                                            #   --idle-time <s> (`1c054b670`): Oblivion, Fallout 3 and
                                            #   New Vegas, --gpu: binds the idle the actor's static pose comes from and
                                            #   draws it at s seconds (finite, >= 0, within the clip), framed on the
                                            #   time-zero bounds; prints an "Idle sample:" line (file, clip, time and
                                            #   duration, the rigid parts that follow a bone and those that stay still,
                                            #   root held: our rule). Refuses, never with a static substitute, an actor
                                            #   with no playable idle, another game, --cpu, --portrait, --head-only,
                                            #   --bind-pose, --anim, the HKX options, --animation-time,
                                            #   --animation-step, --animation-frames and GLB export. The limit and the
                                            #   printed duration are the playback duration the session seeks in, as for
                                            #   render model --time. Capture Native PNG in the Actors view saves the
                                            #   frame on screen, so with the idle playing it is a moment of the idle
                                            #   (Read; pause first for a chosen time). The idle and its rules:
                                            #   records-actors-dialogue.md, "Animated actor previews"; the static pose's
                                            #   rotations are normalized since then (fallout3-newvegas-engine.md).
                                            #   Morrowind (`ec56ade1d`): --gpu draws each --npc actor of a
                                            #   Morrowind master from its body parts (morrowind-engine.md) through the
                                            #   Actors tab's service and the native capture, one PNG each named after
                                            #   the --npc text as typed (spaces and invalid characters become _),
                                            #   printing per actor "<npc>: written <path>" and its "<npc>: not drawn:
                                            #   ..." line. Without --gpu, with an option without meaning for Morrowind,
                                            #   with --glb and in `export npc`, a Morrowind master is refused in one
                                            #   sentence after "Error:", exit 1: "Error: Morrowind actors are drawn only
                                            #   with --gpu, by the live viewer's native capture; the sprite renderer
                                            #   does not compose them." and "Error: export npc does not compose
                                            #   Morrowind actors; draw them with render npc --gpu, or open the plugin's
                                            #   Actors tab and use Export GLB." (measured on the Bethesda session's
                                            #   build 20, with six actors written by --gpu:
                                            #   TestOutput/evidence-20261116/19-evening-cli/out-b20).
                                            #   --level N --seed S (`7880fc51e`; --seed needs
                                            #   --level): ONE NPC (exactly one --npc/--npc-file match, no creature) at
                                            #   player level 1..65535 (statistics not scaled) WEARS one repeatable
                                            #   generated inventory (an empty generation never falls back to the authored
                                            #   one; an incomplete one draws the known items and says why); PNG and plugin
                                            #   sources only. Oblivion NPCs: authored CNTO plus LVLI candidates, no
                                            #   statistics; an NPC COED empties the inventory as partial, and an LVLG, a
                                            #   COED or LVLF bits beyond 0/1 leave that list unrolled.
                                            #   GUI: every Explore > Data > Actors gallery tile (and Assets actor node)
                                            #   is this capture at 96 px, portrait-framed (`27d591291`); ⚠ a tile is
                                            #   stored on disk (`133499bcb`) only from the canonical profile
                                            #   (NativeActorTilePersistencePolicy) with a manifest of every mesh,
                                            #   texture and record input, each re-checked before the stored pixels are
                                            #   served, and only for a game whose compositions were reviewed as complete
                                            #   (NpcBrowserService.TileDependencyRefusal: Oblivion, Fallout 3, New Vegas
                                            #   and, since `d08aa7a76`, Skyrim, whose native full-actor tiles alone
                                            #   qualify: its CPU sprite route stays UnreviewedGame,
                                            #   SpriteTileDependencyRefusal); a memory dump never persists, and ANY
                                            #   FALLOUT_VIEWER_* environment variable, even empty, turns tile reads and
                                            #   writes off. The native tile worker waits, cancelably, for the open's one
                                            #   record-hashing pass before its first lookup
                                            #   (ActorTilePersistence.WaitForContent, `d08aa7a76`), so a new session's
                                            #   first tile is served from disk (before, it drew again while the hash was
                                            #   pending). Accepted 2026-10-29 in the GUI on Brelyna 0001C196's tile:
                                            #   stored once cold, then served in a fresh process with no native render;
                                            #   SkyrimActorTileDependencyRetailTests (Bucket B) states her cold and warm
                                            #   inputs, the hidden staff and the authored HKX included, and an override
                                            #   of either invalidates the stored tile.
                                            #   Exit 1 since `d0c543519` (before, 0) for a handled option error:
                                            #   two or more of --iso, --side and --trimetric; without --glb a missing
                                            #   --npc-file, --dmp-equip without --dmp, and --compare-race-fgts with
                                            #   --no-egt or with no --npc/--npc-file; with --glb --compare-race-fgts,
                                            #   every NpcExportCommandSupport.TryCreateSettings refusal and every
                                            #   NpcExportPipeline.Run input failure. Without --glb, handled missing
                                            #   meshes, extra meshes, ESM, texture or DMP inputs now exit 1 too, as does
                                            #   an ESM load that returns null ("Failed to load ESM file"). No-match,
                                            #   native completion, GPU ShouldAbort and completed-batch results retain
                                            #   exit 0; thrown errors remain exceptions. See model-export.md,
                                            #   "Exit codes for invalid options and missing inputs".
```

## `generate-actor-thumbnails`

Examples and game-specific requirements are in the [actor thumbnail guide](../../actor-thumbnail-cli.md).

- `generate-actor-thumbnails <game-install> -o <dir> [--size N] [--filter F] [--limit N] [--force] [--load-order ...]`
  writes one square PNG per actor. The default size is 512 pixels and the range is 1 to 4096.
- Daggerfall, Fallout and Fallout 2 use the original creature sprites and game palette on Windows and Linux.
  The command accepts the install folder or its data directory and centers the first frame in a transparent square.
- The Windows build uses Direct3D 12 for equipped 3D portraits. It supports NPCs and creatures in Morrowind,
  Oblivion, Fallout 3 and New Vegas. Original Skyrim, Fallout 4 and experimental Fallout 76 support selected NPCs.
  Select plugins explicitly with `--load-order` for Morrowind, Fallout 3 or New Vegas. Use
  `Start-Process -Wait -RedirectStandardOutput` to wait for the Windows GUI executable and capture its output.
- ⚠ An existing file is skipped BEFORE anything is checked or drawn (`skipped-existing`): after a change to the
  drawing code or to the sources, a rerun keeps the old pictures unless `--force` is given.
- The native 3D renderer uses the GUI's existing persistent cache, budget and Off setting. Written items report `pixelOrigin`
  as `persistent-cache` or `rendered`; the summary's `persistentCacheHits` counts successful cached publications,
  separately from skipped outputs. `--force` overwrites output but permits a verified cache hit. Reuse requires
  the same composing code (its assemblies' module version ids), matching complete recipes, source content/order,
  dependencies and canonical native profile; process overrides
  and capture-profile fallbacks refuse persistence. Two fresh output directories distinguish reuse from skipping.
- File name: `npc_` or `creature_`, the FormID as eight hex digits, `-`, then 16 hex digits of the SHA-256 of the
  ordered source paths (full paths, upper-cased on Windows), `.png`: the same actor from another install or load
  order gets another name. `--limit` cuts the selection (sorted by display name, then FormID) BEFORE skips, so it
  does not mean "N new files".
- Each run writes `actor-thumbnails-<UTC time>-<guid>.jsonl` beside the pictures: a batch line (game, sources,
  recipe), one line per actor (`written`, `skipped-existing`, `unsupported`, `failed`, `canceled`) and a summary.
- Exit code: 130 canceled; 1 when an actor failed, no actor matched the filter, the folder is missing or it holds
  more than one base master; 2 when an actor, the game or the build is unsupported, or no base master is
  recognized; else 0. Failed wins over unsupported. A failed actor does not stop the batch; a native cleanup that
  fails does.
- Tests: `ActorThumbnailBatchTests` (default suite). First accepted run (foundation, 2026-11-11): Boone `00092BD2`
  from the installed New Vegas at 512 x 512, written, then skipped unchanged; 27.6 s for both runs.

## Notes that followed `render model` in the command list

`render model` also accepts an exact `geometries/.../*.mesh` path from a recognized Starfield source.
It captures static geometry with a neutral material. The owning NIF supplies the in-game material.
For example, `--asset geometries/03a359b50512e9d05bda/73bdc462c6f68bfe9304.mesh` selects a mesh in `SFBGS008 - Main.ba2`.

```text
                                            #   (`48d99367b`; NativeModelCaptureCommand; Windows build only: the
                                            #   portable CLI exits 2 after checking its options, before opening a file):
                                            #   a NIF MODELS tile (Gallery coverage above), with its preparation, frame
                                            #   and refusals, at --size 64..4096 (default 512): one N x N PNG of the
                                            #   initial pose, transparent, or since `067a93b88` opaque over the stated
                                            #   gray backdrop when a part blends other than by SRC_ALPHA/INV_SRC_ALPHA
                                            #   (only under the default display transform; assets-gallery.md). The
                                            #   source is a loose folder (archives inside
                                            #   it stay unopened leaves) or one BSA or BA2; --asset is the exact path in
                                            #   that tree (an archive's tree starts at its top folder:
                                            #   meshes\clutter\barrelpile01.nif), either separator, case ignored; an
                                            #   absent or ambiguous path, a drive, an empty, . or .. component or a
                                            #   non-model name refuses, never a same-named leaf elsewhere. -o is a new
                                            #   .png, never overwritten (written beside it, then moved). ⚠ REFUSED
                                            #   (exit 2): incomplete external geometry (a tile draws it partial) and
                                            #   every draw a tile refuses. Since `067a93b88` a model whose only
                                            #   obstacle is a part that blends other than by SRC_ALPHA/INV_SRC_ALPHA
                                            #   is drawn opaque over the stated gray backdrop (exit 0) and prints
                                            #   "Drawn opaque over a neutral gray backdrop (shown as 128 of 255):
                                            #   ..." (Cli_ModelNative_StatedBackdrop); under a
                                            #   FALLOUT_VIEWER_* tonemap, exposure or bloom override, or
                                            #   FALLOUT_VIEWER_HDR=0, it stays refused (exit 2) (Read; not run).
                                            #   --animation <path.kf> [--clip i] [--time s]
                                            #   (`79db4e8e4`): one KF of the model's family catalog, as the Assets
                                            #   preview lists it, by its virtual path or its path below the family root;
                                            #   accepted sequence i (default 0) sampled at s seconds (finite, >= 0,
                                            #   within the clip; default 0) and framed on that pose; a nonzero --clip
                                            #   needs --animation, and a KF with no accepted sequence refuses (exit 2).
                                            #   --time s (since `96a527a4e` also without --animation) is the native
                                            #   material-controller clock (UV scroll, alpha and flipbook controllers;
                                            #   with --animation the same s samples both), printed on a "Native
                                            #   material-controller time" line; a time whose controller arithmetic
                                            #   overflows is refused before capture. Prints the binding summary, then
                                            #   the source, asset, primary SHA-256 and mesh parts. Exit 0; 1 a bad
                                            #   argument, a missing asset or geometry, an existing output or a read
                                            #   failure; 2 unsupported; 130 canceled. Accepted 2026-10-27 (receipts
                                            #   under NIF MODELS): Fallout 3 barrelpile01 (exit 0) and antrefusepile05
                                            #   (exit 2 then; since `067a93b88` it is drawn over the backdrop instead,
                                            #   Read; not run), Oblivion bearbody at 512 px, and bearbody with idle.kf
                                            #   at 0
                                            #   and 0.5 s; the foundation (2026-10-29): Morrowind in_lava_1024 and
                                            #   act_hot_oil_512 at 0 and 0.25 s, the 0.25 s images moving (61,928 and
                                            #   61,165 pixels changed) with byte-identical time-zero controls.
                                            #   Since `973031435` (NativeModelCaptureCommand's filter gained
                                            #   InvalidDataException) the exit 1 above holds for an absent, ambiguous or
                                            #   non-model --asset (SelectAsset, before any native work) and for a model
                                            #   with no geometry: one stderr line "Native model capture: <reason>", no
                                            #   PNG (the save follows the capture) and no stack trace; before, these
                                            #   left the command's handler. The filter covers any other
                                            #   InvalidDataException the command raises too; only the absent NIF was
                                            #   run. Measured by the integrator: an empty folder with --asset
                                            #   missing.nif, exit 1 in 0.25 s, "Native model capture: No named NIF
                                            #   exists at the exact path: missing.nif", no stdout, no PNG.
```

## `render classic-model` (`c99c29569`)

Read 2026-11-16 from `CLI/Commands/Render/ClassicModelCaptureCommand.cs` and
`Core/AssetBrowse/ClassicMeshThumbnailSource.cs`:

- `render classic-model <source> --asset <id-or-name> -o <new.png> [--size N]` draws a Daggerfall, Battlespire or
  Redguard mesh as its Explore > Assets tile draws it (assets-gallery.md, CLASSIC MESH TILES): the tile's preparation
  (ClassicMeshThumbnailSource.Prepare) and the native capture's model frame (NpcNativeCapture12.CapturePreparedModel),
  one N x N PNG (64 to 4096, default 512); nothing is stored.
- ⚠ Windows build only: the portable build registers the same syntax and exits 2 after checking its options, before
  opening a file. The Windows exe is GUI-subsystem: run it with `Start-Process -Wait -RedirectStandardOutput`.
- The source is a mesh archive (ARCH3D.BSA, 3D.BSA, 3D.BS6 or a .ROB), opened with the content sniff because ARCH3D's
  nameless records are Model only by their head (one bounded read of each record when the archive opens, by the
  package's review), or a folder, opened as a plain folder: records inside PACKED.DAT (the Daggerfall 1.0 CD) and an
  install root's mounted archives are out of its reach (the gallery reaches the CD's records when the CD is opened at
  its install root). The install around the source supplies textures and palettes, as in the pane.
- --asset is the mesh's relative path in that tree (an ARCH3D object id, 44005 or 44005~1, or a .3D or .3DC name),
  either separator, case ignored. A drive, an empty, . or .. part refuses before any file access; an absent or ambiguous
  path, or a node that is not a classic mesh, refuses after the source opens.
- After the renderer's own [INF] and [WRN] lines, prints "Wrote <path> (W x H).", the stated backdrop line when it
  applies (Cli_ModelNative_StatedBackdrop), one "Note: ..." line per scene note and
  "Mesh <path>: <n> parts, <m> generated textures; mesh bytes SHA-256 <hex>.".
- Exit code: 0 written; 2 a mesh that is declined (unsupported format, over the budget, unreadable) and the portable
  build; 1 a mesh whose reader fails or that yields no drawable geometry (an InvalidDataException, as `render model`), a
  bad selector, size or output, an absent or ambiguous asset, or an existing output (never overwritten); 130 canceled.
- Tests: `ClassicModelCaptureCommandTests` (default suite: required options, selectors, the registration, the portable
  exit 2 without file access, classic meshes only).
- Run on November 16 with the Windows exe of the Bethesda session's build 7 (a kept copy of its output folder, the same
  SHA-256 as the exe of the Explore > Assets looks; TestOutput/evidence-20261116/10-classic-mesh-tiles,
  out-head1/results.tsv): 21818 and 44005 from ARENA2\ARCH3D.BSA, 7ARCH.3D from GAMEDATA\3D.BSA, GSWORD3A.3D from
  3dart\ISLAND.ROB and BWAGA001.3DC from the 3dart folder, each at --size 512, exit 0, each with a new 512 x 512 PNG and
  its "Mesh ..." line: 1, 5, 6, 5 and 10 parts with as many generated textures. GSWORD3A.3D prints one Note
  ("Note: palette island.COL · WORLD.INI world 1 (ISLAND)"), BWAGA001.3DC two (its palette, REDGUARD.COL, and
  "frame 0 of 7; ..."), the two Daggerfall records none. CRAK0000.3D from the Redguard Disc 1 fxart folder exits 2 with
  "render classic-model failed: No reader for Redguard's 3dfx meshes yet (tag v4.0)."; the 21818 command again on its
  own output exits 1 with "render classic-model failed: Output already exists: <path>". Each process took 0.3 to 2.4 s
  from start to exit. No comparison of the pictures with the game or with the gallery's tiles is recorded.

The reader and tests cover the CD example above and the demo's v4.0/v5.0 loose and archived meshes. A new native capture is pending.
Use the fxart folder or its ROB as the source. Keep the original WORLD.INI, sibling palettes and TEXBSI sets in place to reproduce the world's base colors.

## Notes that followed `render classic-world` in the command list

```text
render classic-world <data-root> -e <id> -o <new.png>   # Headless capture of one world's 3D view, composed and
                                            #   lowered exactly as Explore > Maps' presenter does (Windows build only,
                                            #   no window); writes <png>.capture.json beside it. --size WxH (1920x1080
                                            #   default), --pose x y z yaw pitch, --profile <game>, --faithful (point-
                                            #   sampled textures, the viewer's faithful filtering), --hide-layer <set id>
                                            #   (repeatable, e.g. scene.ceilings, as the viewer's Layers settings turn a
                                            #   set off), --fill-view (since `079aea7e1`: fill the output even when the
                                            #   scene states a view shape; travels-mobile.md), --no-fog (since
                                            #   `38de625dc`: a Stormhold or Dawnstar scene without its fog,
                                            #   travels-mobile.md: the hidden set travels.fog.plain is swapped for
                                            #   travels.fog.faded; any other game is refused, exit 2, as "--no-fog
                                            #   applies to Stormhold and Dawnstar only: Arena's 3D scene draws no fog."
                                            #   for Arena; a --hide-layer naming the fog set the choice SHOWS,
                                            #   travels.fog.faded without --no-fog or travels.fog.plain with it, is
                                            #   refused, exit 1, and one naming the set it hides is admitted and
                                            #   changes nothing; --list --no-fog is not refused), --game-lens
                                            #   <strength> (since `92d4b7f3d`: a Stormhold or Dawnstar scene through
                                            #   the game's own depth scale, above 0 and at most 1, as Explore > Maps'
                                            #   Game lens switch draws it at 1; the floor and ceiling stay drawn as
                                            #   the route's lens doors, shut at the game's spots where its own
                                            #   background shows and opening as the lens eases away (since Mobile's
                                            #   P3, 2026-12-09; before, the world source turned them off); at 1 the
                                            #   side walls of the dungeons' sheet read the game's
                                            #   own screen pictures, below 1 they read as before (Stormhold's
                                            #   brick-lines tile through its art map); refused with --no-fog
                                            #   or --fill-view, exit 1, and for any other game, exit 2;
                                            #   travels-mobile.md). Exit 2 =
                                            #   unsupported.
                                            #   ⚑ Palette lights (`c5ccfcdfc`, Shared 31faa56d6): the capture composes
                                            #   as the presenter does, restoring each model's palette light streams
                                            #   after the source lowering (WorldScenePaletteLightStreams.Restore) and
                                            #   naming placements through WorldScenePlacementName, and draws through
                                            #   Shared's palette light route over the source's registry
                                            #   (ScenePaletteLightRouteFactory.ForDocument), as Explore > Maps'
                                            #   presenter draws EVERY source through
                                            #   ScenePaletteLightRouteFactory.Create over the pane's one
                                            #   ClassicPaletteLightRegistry (a factory set only for lit sources would
                                            #   depend on the order sources open: the presenter is built once). Arena,
                                            #   Battlespire, Redguard and Shadowkey draw programs (their lines above),
                                            #   and since `645c3f08c` Stormhold and Dawnstar (their fog,
                                            #   travels-mobile.md): their adapter hides travels.fog.plain, which the
                                            #   receipt's composition.hiddenLayerSets records.
                                            #   Qualified by scoped tests, eight native capture cases and one inspected
                                            #   Azra still; full game parity, exports, GUI acceptance and paired
                                            #   native-memory acceptance are open.
                                            #   <data-root> resolves as Explore resolves the path: a directory = the
                                            #   install at or up to four levels above it, else (since `7da61ac2a`) the
                                            #   Steam Arena folder's immediate ARENA child (any letter case) when
                                            #   Explore's planner (ExploreSourcePlanner.Create) confirms it by its
                                            #   markers with no plugin at the folder or in its Data folder and
                                            #   ClassicGameLocator.DetectFromDirectory names Arena: the adapter opens
                                            #   that child, so the outer folder lists ARENA's catalog (the integrator:
                                            #   byte-identical, 5,603 entries). An exact or containing install wins
                                            #   over the child, and --profile opens the path as given. ⚠ No deeper
                                            #   search (other\ARENA); a folder nothing detects is the usage error "No
                                            #   classic install was detected at or above '<path>'", which names
                                            #   --profile (ClassicWorldNativeCaptureCommandTests); a FILE = the install
                                            #   around it
                                            #   first, else the file itself when it IS the install, by Explore's own
                                            #   method (AssetBrowseSession.DetectInstallFile: a JAR, then a disc image
                                            #   the one disc-install rule admits,
                                            #   ClassicSourceProbe.TryDetectDiscInstall), so the BoS PS2/Xbox
                                            #   .iso/.xiso/.chd, an Oblivion PSP UMD (.iso or .chd) and the Arena v1.07
                                            #   CD (the .chd or a 2048-byte-sector .iso) need no --profile and the
                                            #   adapter opens the image (the UMDs and the CD since 2026-10-15, measured
                                            #   from the stored CHDs: the 2007-2-1 UMD lists 72 zones and draws
                                            #   Anticlere_1 within 3 pixels, at most 3 of 255, of the extracted tree; the
                                            #   CD lists the tree's 890 entries and draws IMPERIAL.MIF byte-identically).
                                            #   ⚠ A disc image of any other game is REFUSED (usage error with the rule's
                                            #   reason; Explore opens it as a plain archive; `stats` fails with the same
                                            #   reason): its readers read directories, so pass the extracted build.
                                            #   ⚠ A .cue/.bin pair passes none of the disc probe's gates: only
                                            #   --profile Arena opens one. --profile skips detection (the named game
                                            #   opens the path as given). A disc-image capture hashes its markers
                                            #   inside the image (ClassicCaptureMarkers, `69a7c34a2`): the same
                                            #   relative paths and digests as the extracted tree. A J2ME JAR capture
                                            #   (Stormhold, Dawnstar) hashes them inside the JAR the same way
                                            #   (`513b9fd84`; Read in ClassicCaptureMarkers, not run: the gate's two
                                            #   Travels entries capture the unpacked trees).
                                            #   ⚠ The Windows exe is a GUI-subsystem app (PE subsystem 2), so PowerShell's
                                            #   `& exe ... 2>&1` neither waits nor captures: it returns at once with no
                                            #   output, $LASTEXITCODE unset, the process still running (measured
                                            #   2026-10-09). Use Start-Process -Wait -RedirectStandardOutput.
```

## Notes that followed `render classic-world-compare` in the command list

```text
render classic-world-compare <accepted.png> <candidate.png> [--report <new.json>]  # The classic capture parity gate's
                                            #   comparer (B15; every build, no GPU): receipts must match (entry, inputs
                                            #   by SHA-256, budgets, display settings, request, adapter, lighting) or it
                                            #   REFUSES (exit 2). ⚑ Capture receipts were
                                            #   bmt-classic-world-native-capture-v2 since `c5ccfcdfc`: a paletteLight
                                            #   object (route revision, programmed materials, each environment's id,
                                            #   digest and the state the eye selects); the lighting facts are (none) for
                                            #   a v1 receipt and for a world with no program, so only a re-lit world
                                            #   refuses against a v1 baseline (category lighting) until a new baseline
                                            #   is accepted (gate entries redguard-start, arena-start, battlespire-l1
                                            #   and shadowkey-azra);
                                            #   ⚑ Effective framing (`906fe97da`, the foundation's commit; read in its
                                            #   code): capture receipts were bmt-classic-world-native-capture-v3 from
                                            #   then until v4 (below). The receipt's request records framingPolicy,
                                            #   "source-aspect" when
                                            #   the scene states a preferred aspect and the picture is contained in it,
                                            #   "fill" when the picture fills the output (--fill-view, or a scene that
                                            #   states none); preferredAspectRatio (the scene's, null for fill); and
                                            #   aspectRatio, the camera aspect after the integer viewport fit. A v3
                                            #   receipt lacking framingPolicy or preferredAspectRatio is malformed, and
                                            #   every receipt needs a finite positive aspectRatio
                                            #   (ClassicCaptureReceipt.ReadFraming). The three are request facts, so two
                                            #   captures that differ in framing refuse in category request ("The capture
                                            #   requests differ (size, framing, fog, alpha, clip policy or explicit
                                            #   pose).", the words since `38de625dc`)
                                            #   and the verdict is Refused whatever their pixels score. Older receipts:
                                            #   a v1 or v2 receipt without preferredAspectRatio reads as fill (its
                                            #   captures filled the output); a v2 receipt with a positive
                                            #   preferredAspectRatio (the source framing of `079aea7e1`, before v3)
                                            #   reads as source-aspect; a framingPolicy a receipt does record must agree
                                            #   with its preferred aspect. Replay: the gate passes --fill-view for a
                                            #   receipt that reads as fill (Get-ReceiptFillView), a baseline entry list
                                            #   may set "FillView" (a boolean, false when absent), and the gate's own
                                            #   receipt records request.fillView. The foundation's record: full
                                            #   production targets and the profiler compiled at `2699b12a1`, then, in
                                            #   its words, "the corrected test-only Full build passed with 0 errors. All
                                            #   117 focused and 10 original structural cases pass, zero skips. Both
                                            #   1920x1080 native fill/contained controls were viewed and replay
                                            #   exactly." (spacing normalized), with the two IDE0011 fixture brace
                                            #   corrections made after that compilation ("not a fresh zero-diagnostic
                                            #   build claim"); "No historical baseline is reaccepted and no
                                            #   original-game pixel fidelity is claimed." Nothing of it was run by the
                                            #   Bethesda session.
                                            #   ⚑ Distance fade (`38de625dc`, the Stormhold and Dawnstar
                                            #   fog, travels-mobile.md): capture receipts are
                                            #   bmt-classic-world-native-capture-v4. request.distanceFade is "on" (a
                                            #   Stormhold or Dawnstar scene with its fog), "off" (--no-fog) or "none"
                                            #   (every other game). It is a request fact as the framing is, so two
                                            #   captures that differ in it refuse in category request. A v1, v2 or v3
                                            #   receipt records no such member and reads as "none": no scene drew a
                                            #   fade before v4. A v4 receipt without it or with another value is
                                            #   malformed, and so is an older receipt that records it ("is recorded
                                            #   only by bmt-classic-world-native-capture-v4 receipts"); a v4 receipt
                                            #   needs the framing members as a v3 does. A fade the source refused still
                                            #   records "on" (it records the request); what was drawn is in the
                                            #   paletteLight block. Replay: the gate reads v4 receipts, passes --no-fog
                                            #   for an "off" receipt (Get-ReceiptNoFog, which refuses a v4 receipt
                                            #   without on, off or none and an older one that records the member),
                                            #   replays such a receipt's own travels.fog.faded with --hide-layer beside
                                            #   it (the capture admits it), a baseline entry list may set "NoFog" (a
                                            #   boolean, false when absent; another type throws), and each request of
                                            #   gate.json records noFog, added within the gate's report schema v3.
                                            #   ⚠ No accepted Travels capture exists: stormhold-camp and dawnstar-map2
                                            #   are gate entry names, not accepted baselines (the foundation's answer
                                            #   of November 16), so D9 invalidated none.
                                            #   ⚑ Game lens strength (T95, Mobile's package, 2026-11-30): a v4 receipt
                                            #   may record request.gameLens, the --game-lens strength (a finite number
                                            #   above 0, at most 1), written only when the capture drew with the lens.
                                            #   A request fact as the fade is: two captures under different strengths,
                                            #   or one with and one without the lens, refuse in category request. A
                                            #   receipt without the member reads as "(none)"; 0, a value outside
                                            #   (0, 1], a string, or the member in an older receipt is malformed
                                            #   (ClassicCaptureReceipt.ReadGameLens). Replay: the gate passes
                                            #   --game-lens with the recorded strength (Bethesda's part of T95).
                                            #   ⚑ Lens state (design d20, Mobile's P3, 2026-12-09): the lens eases
                                            #   with the pose, so a v4 receipt may record paletteLight.lens, the state
                                            #   the route drew with at the capture's eye: {fade, ahead: [x, y, z],
                                            #   artFade}, both fades finite from 0 to 1, ahead three finite numbers.
                                            #   A lighting fact (fade=F;ahead=X,Y,Z;artFade=A, or "(none)" without
                                            #   the member): two captures at poses whose states differ refuse in
                                            #   category lighting. Any other shape, or the member in an older
                                            #   receipt, is malformed (ClassicCaptureReceipt.ReadLensState).
                                            #   then exact, or luma deltas within the stated tolerance (exit 0), else exit 4.
                                            #   ⚠ The control: the accepted image against its own horizontal MIRROR must
                                            #   exceed the tolerance, else nothing passes (a chirality regression must show).
                                            #   Driver: tools/scripts/Invoke-ClassicCaptureGate.ps1 (-AcceptedDirectory <set>
                                            #   -OutputDirectory <new>; without -AcceptedDirectory it captures a baseline).
                                            #   Eleven entries: the five games, Oblivion PSP Rhalta_2 (2007-1-31) from
                                            #   the tree and from its UMD image (entry Media; -DataRoot keys such an
                                            #   entry by its name, never by its game), Brotherhood of Steel's BAR per
                                            #   console, the Stormhold camp and Dawnstar map 2 (travels-3d).
                                            #   Captures run BelowNormal at any time (OD-4, 2026-10-14). A 30 s window
                                            #   under 5% of a core with a Ready thread is STARVED (hybrid CPU: BelowNormal
                                            #   gets no CPU while the E-cores are busy): not counted against the timeout,
                                            #   and past -StarvedLimitMinutes (120) the entry is capture-starved, never
                                            #   failed as hung. Receipt bmt-classic-capture-gate-v3 (v3: each candidate's
                                            #   palette light summary; accepted sets may hold v1, v2, v3 or, since
                                            #   `38de625dc`, v4 capture receipts; each request records
                                            #   noFog since then, within v3).
                                            #   Structural half: ClassicCaptureStructuralParityRetailTests (RUN_BUCKET_B=1 AND
                                            #   RUN_GPU_TESTS=1; needs the -Full build). Design: one-world viewer section 4.2.
```

## Notes that followed `render world-terrain` in the command list

```text
                                            #   (`6b17b40e9`; Windows build; Oblivion, Fallout 3, NV, Skyrim; Fallout 4
                                            #   since `8ed5f0ce2`): orthographic, neutral light, no references, dry
                                            #   unless --water; an LTEX without a selected diffuse fails, no default;
                                            #   since `8ed5f0ce2` a TXST with no TX00 gives its MNAM material path,
                                            #   whose diffuse the material loader reads (Fallout 4: LTEX 0x0014EC5C
                                            #   names TXST 0x0014EC5E, MNAM only:
                                            #   Landscape\Ground\DebrisGroundTile.BGSM). --cells 1..32 (4), --size
                                            #   64..4096 (1024), --textures-archive (ordered; replaces discovery).
                                            #   --imagespace (`255e90c0e`; FO3, NV, Skyrim; FO4 since `8ed5f0ce2`): none
                                            #   (default: the plain clamp, no grade), automatic (the viewer's precedence
                                            #   for the CELL under the projection's focus; an unresolved parent route or
                                            #   a missing authored IMGS refuses) or one exact IMGS; one fresh
                                            #   adaptation; on FO3, NV and FO4 automatic adds the weather's grade (see
                                            #   --hour), without modifier clocks. --water (`91d5763e5`): the CELL water
                                            #   the 3D view keeps (WorldWaterCatalog and its spatial index over the
                                            #   selected cells only: a hidden cell's kept water frames the capture, and
                                            #   a region with no terrain but such water is captured; no halo cell adds
                                            #   water), materials from the camera cell's override, else the world's
                                            #   WATR, else (Fallout 3, New Vegas) the engine's default WATR, drawn
                                            #   through the viewer's orthographic water fallback at time zero (no
                                            #   perspective refraction or reflected scene content); prints the admitted
                                            #   and drawn cells, the resident textures, the pipeline, technique and
                                            #   limitation. Perspective and night parity are open. --hour h
                                            #   (`7cb7139cc`; 0 up to 24; Fallout 3, New Vegas and Fallout 4 (since
                                            #   `8ed5f0ce2`), else exit 2; `render world` takes it too): the 3D view's
                                            #   b3 atmosphere for one hour and one weather, the climate's first ungated
                                            #   default or --weather <FormID|plugin:FormID|EditorID> (needs --hour; a
                                            #   world with no climate or weather exits 1): its light direction, sun
                                            #   color, ambient and sunlight scale, HDR lane on, no shadows, fog, sky or
                                            #   placed lights; the automatic grade evaluates at the same hour and
                                            #   weather (climate-default-<h>h, -noon at 12); prints a Lighting: line.
                                            #   Without --hour the neutral constants stay byte for byte. Qualified by
                                            #   the foundation (2026-10-29): two inspected `render world --water
                                            #   --imagespace none --hour` captures of New Vegas Lake Mead (WastelandNV
                                            #   (19, 12), one cell, --weather NVWastelandClear) at 12 and 18.5, the
                                            #   placement and framing unchanged and the sunlight color changed; both are
                                            #   dark, so the brightness is not established. Exit 0, 1, 2 unsupported,
                                            #   130 canceled. Fallout 4 (`8ed5f0ce2`): the climate's color windows widen
                                            #   by the plugin's fDaytimeColorExtension GMST as in the 3D view (none or a
                                            #   non-finite value: the viewer's fallback); automatic grades by the
                                            #   weather's IMGS bands at noon or --hour through the viewer's modern
                                            #   evaluator (GpuTonemapMode.EngineFallout4), and a band IMGS without
                                            #   retained Fallout 4 HDR data exits 1; an explicit IMGS or none applies no
                                            #   weather. Qualified by the foundation (2026-11-11) with the focused cases
                                            #   (WorldTerrainFallout4Tests, Fallout4LandscapeMaterialTests), the
                                            #   original Commonwealth case (Fallout4WorldTerrainCaptureRetailTests) and
                                            #   two inspected 1920 x 1920 terrain captures; not yet checked in the GUI.
                                            #   Fallout 76 since `7849eb4ff` (a standalone master only), and the camera
                                            #   fit of `67538b2d6` in every game: the section "Fallout 76 world captures
                                            #   and the fitted camera" below.
```

## Notes that followed `render world` in the command list

```text
render world <plugin> -w <world> --x X --y Y -o <new.png>  # The same capture plus the viewer's placed objects and
                                            #   supported actors (`8cb516243`; --meshes-archive ordered, else discovered
                                            #   beside the selected plugins). Fallout 3 and New Vegas go through a
                                            #   selected load order (the input alone without --load-order);
                                            #   PluginLoadOrder.Open refuses any other game's order (exit 2), so Skyrim
                                            #   is refused, and so is an Oblivion or Fallout 4 --load-order. ⚑ A PC
                                            #   Oblivion input without --load-order is a STANDALONE source since
                                            #   `c117ef2aa`: its own semantic parse, terrain, hidden quadrants and
                                            #   records kept as parsed (no load-order view, so no LAND inheritance is
                                            #   rebuilt over them), -w resolved in its own records, assets discovered
                                            #   beside it, and actors from its physical records
                                            #   (CreateStandaloneOblivionActors: NpcAppearanceResolver over a one-plugin
                                            #   order, each actor keeping its source path, FormID and record offset; a
                                            #   deleted or duplicated base, or one whose FormID an unrelated record also
                                            #   uses, gives no actor). Admitted only for a little-endian master with
                                            #   20-byte record headers, TES4 flags & 0x201 = 1, exactly one 12-byte HEDR
                                            #   as its first subrecord, no MAST and a master count read as 0, else exit
                                            #   2; a malformed header, or an appearance record (NPC_ or WEAP in the
                                            #   tests) whose FormID names an unavailable source slot, exits 1, while
                                            #   other records' slot outliers (Oblivion.esm holds REFR ones) keep their
                                            #   clamped identities. Preparation reads, indexes and hashes the whole
                                            #   plugin whatever the requested cells. Qualified by the foundation
                                            #   (2026-10-29): the 17 WorldOblivionNativeSourceTests cases, the Bucket-B
                                            #   WorldOblivionNativeSourceRetailTests on the installed Oblivion.esm (ACHR
                                            #   and ACRE actors, each on its own undeleted record; Tamriel (0, 0)'s LAND
                                            #   data and hidden quadrants unchanged, its placement list holding grass)
                                            #   and one inspected 1024 x 1024 capture at Tamriel (0, 0): 2,847 placed
                                            #   draws, 0 unresolved model paths, terrain, trees, vegetation and ruins
                                            #   visible. Open: the grass material and its perspective fade, the GUI,
                                            #   full world parity and drawn Oblivion actors (the inspection names none);
                                            #   a square capture is no owner review card. Placements bucketed by world
                                            #   position, persistent and cross-cell ones included; NIF water geometry,
                                            #   weather and quest state not drawn (CELL water with --water, as above:
                                            #   blended placements split below and above it as the viewer's orthographic
                                            #   export draws them). ⚠ Fallout 3 and New Vegas stay UNQUALIFIED: none of
                                            #   the three earlier commits claims acceptance (`91d5763e5` qualified
                                            #   original Anvil terrain and water captures). ⚑ A PC Fallout 4 input
                                            #   without --load-order is a STANDALONE source since `f97edbbcd`
                                            #   (ValidateStandaloneFallout4Source): 24-byte record headers whose first
                                            #   subrecord is HEDR, TES4 flags & 0x201 = 1, no MAST and a master count
                                            #   read as 0, else exit 2; a truncated or malformed header, or a HEDR that
                                            #   is not exactly one 12-byte subrecord, exits 1; the header is bounded by
                                            #   the file's length, never by the mapping's page padding. The current
                                            #   actor catalog retains physical NPC sources and composes supported
                                            #   authored appearances in a stored pose (see the current support above). The capture
                                            #   publishes the mesh cache's precombined art source before its first bake
                                            #   and clears it first on disposal, so XCRI-listed references hide and
                                            #   their PreCombined _OC.NIF draw as in the 3D view (fallout4-fallout76.md;
                                            #   no option turns them off); WorldReferenceCaptureCells keeps a selected
                                            #   cell's listed references with that cell, and an owner outside the
                                            #   selection leaves its references drawn one by one. The objects line
                                            #   counts each combined model once, not each reference, and lists an
                                            #   existing model with no accepted submeshes as unresolved; Fallout 4 also
                                            #   prints "The source-read list excludes paged CSG geometry." ⚠ A capture
                                            #   whose mesh, CPU texture or GPU texture session overflows its
                                            #   4,096-receipt history, or whose GPU read receipts are incomplete,
                                            #   refuses ("Native object capture source evidence is incomplete.",
                                            #   followed since `1ff9b2dd2` by each session's Sequence and
                                            #   ReceiptsTruncated). Since `62531367f` a selected source reads each
                                            #   material file once while that read stays current (an LRU of 4,096 paths,
                                            #   the least recent evicted) and replays its receipts, so repeated material
                                            #   lookups no longer fill the history; failed and fallback reads are not
                                            #   kept, and more than 4,096 actual reads still overflow it. Qualified by
                                            #   the foundation (2026-11-11) with the focused cases
                                            #   (WorldFallout4NativeSourceTests,
                                            #   WorldReferenceCombinedCaptureCellsTests,
                                            #   WorldCombinedArtPublicationTests) and one hardware 1920 x 1920 capture
                                            #   of Commonwealth (7, -4) showing 2,159 placed objects and no unresolved
                                            #   model paths; since `62531367f` its 3 x 3 Commonwealth capture passes in
                                            #   38.909 s (13,895 placed objects, 7 unresolved model paths, 4 omitted
                                            #   water placements; 1920 x 1920 at 21.5 h, CommonwealthClear), still
                                            #   orthographic without sky, fog, shadows, placed lights or water, and
                                            #   paged CSG read coverage stays open; not yet checked in the GUI. --detail
                                            #   (PERF-P2, `8ceb7e939`; `render world-terrain` takes it too): faithful
                                            #   (the default), performance, quality or saved; full and defaults are
                                            #   refused by the parser. Every value but saved resolves that preset with
                                            #   no row changed and never reads workflows.json; saved reads the app's
                                            #   Settings > Performance choices read-only
                                            #   (FileViewerDetailSettingsSource, by the app store's own path rule: a
                                            #   missing, unreadable or invalid file is Faithful plus one stderr line).
                                            #   The run resolves ONCE: the placed-object pass sets Merged models from
                                            #   that instance (WorldReferenceCaptureContext.Detail), and one receipt
                                            #   line follows the result line, its fields in a fixed, append-only order:
                                            #   detail.mode (saved, faithful, performance, quality), detail.preset,
                                            #   detail.changedRows (the applying rows changed from the preset), then per
                                            #   row {value, source (preset or changed), applies, gameRead}, then
                                            #   detail.renderDistanceUnits, memory.decodedCacheBytes and
                                            #   memory.uploadRingBytes (null on the command line: no draw distance,
                                            #   memory not recorded), then detail.drawDistance, detail.lodDistance and
                                            #   detail.cellLods (PERF-P3b, `d0a159719`), each {value (the chosen word:
                                            #   best, low, game, never, or cells), source, applies, gameRead}, then
                                            #   detail.groundDetail (`1582ee471`: game or the cells, 8, 16, 32 or 64;
                                            #   it applies only to a Fallout 76 perspective view); render
                                            #   world and render world-terrain resolve them for an orthographic capture,
                                            #   where they never apply (render world-terrain --view perspective,
                                            #   `6cccb3d98`, resolves them for a perspective view and prints
                                            #   detail.renderDistanceUnits). The default on Fallout 4 prints
                                            #   detail.mode=faithful; detail.preset=faithful; detail.changedRows=[];
                                            #   detail.mergedModels={value=true, source=preset, applies=true,
                                            #   gameRead=true}, then the three nulls, then detail.drawDistance,
                                            #   detail.lodDistance, detail.cellLods and detail.groundDetail at
                                            #   Faithful's best, game, true and game, each source=preset,
                                            #   applies=false, gameRead=false; world-terrain
                                            #   draws no references and prints the receipt of what it resolved. The 3D
                                            #   view's window capture writes these eleven fields, its draw distance and
                                            #   memory budgets included, while a reference pipeline exists (else every
                                            #   field null). Since PERF-P3b (`8e76923ef`) the window resolves the View
                                            #   rows for a perspective view, so its detail.drawDistance and
                                            #   detail.lodDistance apply in Morrowind to Starfield (detail.cellLods in
                                            #   no game; detail.groundDetail in Fallout 76 only, since `1582ee471`), and
                                            #   detail.renderDistanceUnits is the distance the view draws:
                                            #   it is set from the rows when a world loads and when they change, and
                                            #   Page Up and Page Down save their step of the requested distance as a
                                            #   row change; the profilers' poses and a FALLOUT_VIEWER_STRESS_SCENE
                                            #   bookmark can change it afterwards, unsaved; the view's 800,000-unit
                                            #   limit or a temporary memory limit can hold it shorter.
                                            #   ⚠ faithful draws what the command drew before P2 (Merged models on);
                                            #   --detail quality draws Fallout 4's listed references one by one, so
                                            #   compare receipts before comparing captures. GameRead never changes with
                                            #   the preset. Qualified by the foundation (November 12) in its combined
                                            #   batch: 530 cases and both builds; the capture check with and without
                                            #   --detail quality is still owed (its capture hit the 4 GiB guard).
                                            #   Fallout 76 since `7849eb4ff`: a PC master without --load-order is a
                                            #   STANDALONE source (now including supported authored actors; a --load-order
                                            #   exits 2), and the camera fit of `67538b2d6` in every game: the section
                                            #   "Fallout 76 world captures and the fitted camera" below.
```

## Fallout 76 world captures and the fitted camera (`7849eb4ff`, `67538b2d6`)

Read 2026-11-13 from `CLI/Commands/Render/WorldTerrainNativeCaptureCommand.cs` and, in `CLI/Rendering/World/`,
`WorldTerrainCaptureGeometry.cs`, `WorldTerrainNativeCapture12.cs`, `WorldCaptureBounds.cs`,
`WorldTerrainCaptureCamera.cs`, `WorldReferenceNativeCapture12.cs` and `WorldWaterCaptureContext.cs`. The results are
the integrator's (its records `docs/complexity/fo76-cli-regex-20261112.json`,
`docs/complexity/world-capture-framing-20261112.json` and
`docs/complexity/fo76-material-swap-callable-cost-20261113.json`).

- Admission (`7849eb4ff`): `render world-terrain` and `render world` take a STANDALONE PC Fallout 76 master.
  SupportsStandaloneWorldSource admits Oblivion, Fallout 4 and Fallout 76, and ValidateStandaloneFallout76Source is the
  Fallout 4 check above with the game changed (ValidateStandaloneCreationSource): 24-byte record headers whose first
  subrecord is HEDR, TES4 flags & 0x201 = 1, no MAST and a master count read as 0, else exit 2; a truncated or malformed
  header, or a HEDR that is not exactly one 12-byte subrecord, exits 1. `render world` runs it through
  CreateStandaloneWorldActors, which now catalogs eligible physical NPC records for lazy actor composition;
  `render world-terrain` remains terrain-only and validates the source itself. ⚠ REFUSED (exit 2): a --load-order
  (PluginLoadOrder.Open, reached through SelectedViewCli, admits only Fallout
  3 and New Vegas, a single plugin included), --water (ValidateWaterSupport), --hour, and every --imagespace but none
  (the default, the plain clamp with no grade; GammaAces until the owner ruling of December 17, 2026, which removed
  that mode: nothing uses it any more).
- Scope, printed after a Fallout 76 capture in place of the usual scope line: `render world-terrain`
  (Cli_WorldTerrain_Fallout76Scope) "Fallout 76 near terrain and materials from attached BTD data, with a fitted
  orthographic camera and neutral lighting. Actors, water, distant terrain/object LOD, atmosphere and runtime state are
  not captured."; the current `render world` scope (Cli_WorldNative_Fallout76Scope) includes supported authored human
  actors in a stored pose alongside near terrain and placed geometry, with a fitted orthographic camera and neutral
  lighting. Animation, water, distant terrain/object LOD, atmosphere and runtime state are not captured.
  Placed objects take the 3D view's material swaps
  (fallout4-fallout76.md, Fallout 76 material swaps).
- Terrain: every cell of the square, and of its one-cell texture context halo (checked, never drawn), must carry its
  attached BTD heights (Heightmap.ExactHeights, decoded lazily by BtdHeightSource at BtdFile's cell origin, res/2 + 128c
  since `2feedf974`: fallout4-fallout76.md), a 129 x 129 grid at 32 units in 4,096-unit cells
  (WorldTerrainCaptureGeometry.GridSizeForGame: 129 for Fallout 76, 33 for the other games). A cell with no attached
  grid exits 1 ("missing terrain cannot be captured as a flat substitute"); another grid or cell size exits 2. The
  camera bounds take every visible native vertex (IncludeBounds: the 33 x 33 decoded view decides only the hidden
  quadrants, never an extreme; a non-finite visible height exits 1), and each cell's texture set is built on the 129
  grid. Since `ba8731308` the capture reads these heights strictly (LandHeightmap.GetRequiredExactHeights, served by
  BtdHeightSource.GetRequiredExactHeights): a cell whose BTD tile could not be decoded, or whose source is disposed,
  is refused like a missing grid (InvalidDataException, "cannot be captured as a flat substitute") instead of
  drawing flat. ⚠ The GUI read (GetExactHeights) stays tolerant: there a failed tile is still a grid of zeros,
  cached with its failure, so the strict read of the same cell refuses it. An authored height of zero passes both.
  The integrator's record: docs/complexity/btd-strict-capture-review-20261113.json.
- Ground (`1582ee471`): the orthographic captures of both commands keep drawing this near cell ground
  (TerrainRenderer12 on the 129 x 129 grids, every cell of the square). The 3D view's Fallout 76 perspective frames
  draw the game's five grids instead (fallout4-fallout76.md, Fallout 76 terrain LOD), so the ground of these
  captures is not the ground of a GUI capture of the same place, and detail.groundDetail never applies to them.
- Camera (`67538b2d6`; both commands, every game they admit): orthographic, square, from the fixed three-quarter
  direction normalize(1, -1, 1.2), fitted to the PROJECTED extremes, in that same orientation, of what is visible
  (WorldCaptureBounds): every visible terrain vertex, the four corners of each kept water footprint (--water) and the
  eight transformed corners of each decoded placed mesh's local bounds, plus reach spheres for billboards and Physics
  Lite sway and one sphere per card for static baked particle cards. The half width is 0.55 x the larger projected span
  (a 10 percent margin, 5 percent on each side); depth is padded by 0.1 x the world box's half-diagonal. Before
  `67538b2d6` the eight corners of the world-axis box were projected and fitted, which framed loosely. ⚠ One placement
  whose draw-time deformation has no qualified reach (skinned animation or submesh, rigid node animation, live
  particles, a leaf billboard that is not a baked card, tall grass, spline wind, a billboard with sway) sends the WHOLE
  capture back to the world-box fit and prints once "Camera bounds: legacy world-box fit for <model> (<reason>).": look
  for that line before comparing two captures' framing. A newly decoded placement may refit the camera, which restarts
  the ready count.
- Perspective ground grids (`6cccb3d98`; the view's composition `056ee2b80`; ownership and cancellation signatures
  `95407f5d6`): `render world-terrain --view perspective` draws ONE perspective frame of Fallout 76's ground grids
  (TerrainClipmapRenderer12: fallout4-fallout76.md, Fallout 76 terrain LOD) through the same windowless device. The
  default is `--view orthographic`, so every earlier command line is unchanged; `render world` takes the option and
  refuses perspective (exit 1, "--view perspective is render world-terrain's alone: it draws the Fallout 76 ground
  grids without placed objects."). Each frame follows the live frame's order
  (WorldTerrainNativeCapture12.CaptureGrids): Update at the eye with live memory admission off, the far plane of
  TerrainClipmapViewPolicy.PerspectiveFarPlane (max(2R, the grids' reach) + |eye z| + 2 cells), PrepareLivePass with
  aspect 1, Render with a render origin of zero. The frame is read back after three consecutive frames in which
  StreamingQuiescence.IsQuiesced (strict) holds over the grids' stats and the live pass listed patches. A drawn level
  0 other than the width asked for fails ("the picture is not published"), and 90 seconds without a settled frame
  fail with every gate term of the last frame (both exit 1).
  Camera (TerrainClipmapCaptureCamera): CameraState's defaults, FrameExterior at the square's center with 4,096-unit
  cells, the whole camera then raised by the square's highest terrain height, so it stands two cells south of and
  eight cells above the ground it aims at; the image is square. ⚠ Since `056ee2b80` the view is the translation by
  the negated eye times the camera-relative rotation. Before it the view was built from the eye plus the forward
  vector, which rounds the direction at large coordinates: at y = -268,288 a float step is 0.03125, so a forward y of
  about 0.24254 became 0.25.
  --detail resolves for a perspective view: Ground detail gives level 0's width, and R is the 3D view's full detail
  at 4,096-unit cells, clamped to 4 cells .. 800,000 units and printed as detail.renderDistanceUnits (65,536 under
  Faithful). The inputs are found as `world lod --terrain` finds them (TerrainClipmapCaptureSources): the plugin
  folder's mesh archives give the world's .lod grid, and the loose Terrain\<EditorID>.btd is taken from the Data
  folder of the archive that holds it. Either one missing, or grids that do not load, exits 1 with the reason; the
  near ground is never drawn in their place. ⚠ REFUSED before any file access (exit 1): --water, --hour, --weather
  and --load-order; another game exits 2.
  Scope line (Cli_WorldTerrain_GridsScope): "Fallout 76 ground grids, one perspective frame from one fixed camera,
  live memory admission off, fixed neutral lighting: no camera motion, no memory-pressure recovery, no sun shadows, no
  water mirror, no atmosphere or fog, no placed objects, no water. A diagnostic of the grids, not the app window's
  view." No resident texture count is printed (the result line says "resident textures not counted").
  Measured (the integrator's, November 15, at `056ee2b80`, hardware adapter): Appalachia (-16, -64), one cell, 1920 x
  1920, Faithful: passes in 40.759 s after 109 frames; level 0 of 1,024 texels, 5 levels drawn, patches kept by level
  0 to 4: 4,096, 2,112, 356, 0 and 0 (written 6,564, truncated 0), far plane 478,321, reach 421,401, eye (-63488,
  -268288, 48728). In its words: "Terrain coverage is present with visible large material-color boundaries", and the
  picture "does not qualify live motion/pressure recovery, shadows, mirror, atmosphere, water, objects or engine
  texture blending/tint". Seen in that picture at full size: thin dotted dark lines that run straight across the upper
  left and meet at a corner. They were the grids' level edges (level 0's west, north and east edges and level 1's north
  edge), where 1 or 2 of a pixel's 4 samples kept the clear color (measured on the picture twice, by the package's
  report and by its independent verification, FO76-GROUND-SEAMS): every coarser level discarded each pixel whose center
  lay inside the finer level's window, and under 4x multisampling that also dropped its samples outside the window.
  Since `f9d2e0f35` no level clips where its ring hole is whole patches, as at the game's width with every level drawn,
  and elsewhere the clip is per sample (fallout4-fallout76.md). No capture of `f9d2e0f35` has been made (the package's
  acceptance script, seams_accept.py, has run only on this picture), so this file does not say the dots are gone: the
  WARP cases show the pixel program's rule, not this picture. Material areas that meet in square steps remain (the
  seams' agreement and filter are open: fallout4-fallout76.md). Not measured: memory, and any wider Ground detail
  (whether 90 seconds fill one is open: about 289 frames at 32 cells and 1,171 at 64 through the ring, Arithmetic).
- Measured (the integrator's; Appalachia (-16, -64), one cell, 1920 x 1920; the records of `67538b2d6` and `973031435`
  give `render world SeventySix.esm --worldspace 0x0025DA15 --x -16 --y -64 --cells 1 --size 1920 --detail faithful
  --imagespace none`, the `7849eb4ff` record no command line; hardware adapter recorded at `7849eb4ff` and `973031435`):
  at `7849eb4ff` 1 cell, 4 quadrants, 6 terrain textures, 161 placed objects and 0 unresolved model paths in 90.741 s,
  sampled peak 8,216,748,032 private bytes; at `67538b2d6` the same 161 and 0 in 70.099 s, sampled peak 9,612,513,280
  private bytes, no camera-bounds fallback line, the narrower fit accepted on inspection with no visible clipping; at
  `973031435` 161 and 0 in 90.923 s, observed peak 8,324,321,280 private bytes. ⚠ ONE cell costs 70 to 91 s and 8.2 to
  9.6 GB of private bytes at the observed peak (sampled, as the records of `7849eb4ff` and `67538b2d6` say: spikes
  between samples are not measured): check the memory headroom before a larger --cells. The three recorded runs are
  `render world`; no orthographic Fallout 76 `render world-terrain` run is recorded (its one perspective run is
  in the item above). Limits: near terrain and static placed geometry under neutral lighting; not the game's
  look (material parity open); the ground contact plausible on inspection only (the earlier numeric alignment
  kept, not remeasured); not the GUI, not exports. Open: actors, water, atmosphere, distant terrain and object
  LOD.

## The live memory census of the 3D view's placed references (`7228aff50`)

Read from `ReferenceRenderer12.AdvanceLiveMemoryCensus`, `ReferenceMemoryCensusGatherer12`,
`ReferenceMemoryCensusPolicy12`, `ReferencePlacementReach12`, `ReferencePlacementSpatialIndex`, `ReferenceMeshDemand12`,
`ReferenceGeometryPressurePolicy12` and `FullDetailMemoryPolicy` (`7228aff50`; the reference renderer's, so every game
whose placed objects it draws). It replaces the census of `cc687c4e0`, which was rebuilt in one frame inside the drawn
cull whenever the camera moved 512 units per axis: measured on that code in Fallout 76 at a 61-cell view distance, it
forced a frustum-off cull of about 15.7 k cells and 2.6 M candidates, and frames of 2.2 to 5.0 s while the camera moved.

- What it is for. With the live memory policy on (the viewer's default, the profiler's `--adaptive-render-distance`),
  the census is the set of complete mesh admission keys (source, appearance, flames, combined origin) the drawn radius
  can need, with every instance position. It protects those meshes from eviction, ranks inactive ones by their nearest
  instance, records hard-budget refusals and is the witness the radius governor (FullDetailMemoryPolicy) needs before it
  steps the radius down or trims.
- The drawn cull. Frustum broadphase in every frame, its own cache and 512-unit pose window, no census term. A bucket is
  tested against its stored bounds (OBND spheres, or the 4,096 fallback); one the frustum and ring reject is still
  admitted when the test passes with the margin grown by the largest enlargement any of its placements' known resolved
  spheres has over the stored one (per mesh: local radius x largest scale + largest offset of the origin from the stored
  center less the stored radius). So it draws what a frustum-off establishment drew; unresolved meshes are judged by
  stored bounds in both, and a radius that is not finite is ignored for the enlargement (its mesh keeps the
  stored-bounds verdict). A resolved radius that is added or raised re-culls the cached survivor set (after the
  streaming debounce), whether or not the count of known radii changed. Exact passes get the same admission, so a
  capture can gain placements at the frustum edge: the placed-object counts this file records from before `7228aff50`
  were not captured again. The non-frustum rule (square reach, grass hard end, small-prop distance LOD) is one function,
  ReferencePlacementReach12, run by the drawn cull and the census.
- Envelope. Slack S = a quarter of the drawn radius R, clamped to 1 to 4 cells. The census admits at its origin o with S
  on the per-axis terms (square reach R + 1 cell + r + 512 + S; cell query R + 1 cell + S; bucket reach (R + 1
  cell) x 1.41422 + S x 1.41422) and 1.41422 x S on the straight-line terms (grass hard end; small-prop cutoff 0.6 R +
  1.41422 x S). It has no frustum and no shadow ring.
- Coverage. A census at (o, Ro, S) covers a camera at (c, Rc) iff Rc <= Ro, the Chebyshev distance |c - o| <=
  C = S - 1,024, and the largest resolved-bounds enlargement G of a mesh resolved or grown since the census began
  satisfies |c - o| + G <= C (any growth fails with distance LOD on). For radii as known when each placement was tested
  (and growth inside that margin) every drawn establishment inside the coverage is a subset of the census
  (ReferencePlacementReachTests). Otherwise the readers are on the stand-in (coverage 7, BoundsGrew, for growth).
- Gathering. A census starts when none is usable, the radius changes, a changed identity queued a refresh, or the camera
  is half the coverage reach from the published origin; it is centered on the camera. It runs in slices on the render
  thread after the drawn cull: the batch build's budget (2 ms by default) while covered, 4 times that on a stand-in,
  back to the base after three consecutive escaped censuses without a publication; at least one cell a frame, so a slice
  may exceed its budget by one cell or bake (not a frame-time guarantee). It stages 8 bytes a placement in a builder
  that reuses its lists, and publishes in one call, copying the positions, only when every cell is gathered. An
  in-flight census is cancelled when the world, visibility key or radius changes or the camera leaves the coverage it
  can give, and restarted at once.
- Changed identities. The source-key memo lives one frame, but a key staged in an early slice is published unchanged.
  Every live lookup of a key that is not a member is compared with the members by stem (the key without its 64-hex asset
  digest); a key whose stem matches a member under another digest is a changed identity: protected, not covered for
  decode priority or refusal, and a new census is queued. A publication keeps a changed identity it does not hold while
  its stem still matches a member under another key (the census began before the change), with the refresh still queued;
  a census gathered after the change holds the new key and clears it.
- Stand-in. Without a usable census the readers protect the last census's members, every key a live request noted since
  coverage was lost (render, generated-mesh and collision requests) and every changed identity; other residents and
  nodes go one at a time by recency through the existing exact-victim retirement; decode order is the caller's; the
  governor gets no trim and no radius step except the one reduction an overflow gives (below), and a pending inactive
  trim is cancelled when coverage is lost. The memory policy (InactiveTrimRequestPolicy) requests a cancelled trim again
  at the first frame whose census is complete, with no overflow latched, while Shed or the hold that asked for it still
  holds; if neither holds then, the trim is forgotten. Still declined: an insertion when every LRU entry is protected,
  every request while the previous victim's retirement is pending, and every attempt for a mesh larger than the whole
  budget (declines that existed before), and an insertion while a protection set is full (new with the protection
  overflow). Each is counted once and the last refused insertion's path is logged.
- Bounds and protection overflow. At most 2^25 placements and 2^18 keys (and paths) per census, 2^18 each for the
  request set and the changed set (the byte figures, about 256 MiB of positions, 150 MiB of key tables and 85 MiB per
  protection set, are estimates from field layouts, not a bound). A census past a cap is never published. A full
  protection set is never dropped to recency: it stops every live eviction until it recovers.
- Overflow reason. A storage or protection overflow sets the snapshot's CensusOverflowed and OverflowRadius, never
  IsComplete or BudgetUnreachable. The radius policy steps the radius down once for it, only when retirement is not
  pending, the observed revision is current and the overflow radius is the drawn one; the renderer clears its latch on a
  world, visibility or radius change, and a protection latch also when the set recovers before its reduction landed (no
  reduction then; the same reason again is a new overflow). At the 4-cell floor nothing steps and the latch stays. An
  overflow authorizes no trim and no census-based eviction. The Fallout 76 ground's own FullDetailMemoryPolicy keeps its
  step rule (fallout4-fallout76.md): the overflow reason is the radius policy's only.
- Exact passes (captures, exports, the 2D overlay) suspend the census; nothing is reset when the live view returns.
- Frame log (WorldRenderStats, the jsonl `refs.` fields, profile.log): refMemoryCensusMs (the slice alone), CollectMs,
  PublishMs, StepMs (the whole step), BudgetMs, Phase (0 idle, 1 gathering, 2 published this frame, 3 overflowed),
  Coverage (0 off, 1 covered, 2 no census, 3 escaped, 4 superseded, 5 radius grew, 6 overflowed, 7 bounds grew),
  CancelReason (0 none, 1 escaped, 2 visibility, 3 radius, 4 world, 5 overflow), EscapeStreak, Overflows, CellsVisited,
  CellBakes, MaxCellMs, CellsDone, CellsTotal, PlacementsWalked, SourceKeyCalls, Placements, DistinctPaths,
  DistinctIdentities, GatherFrames, ThreadAllocatedBytes, GcGen0 to 2, OffsetUnits (-1 without a census), SlackUnits,
  BoundsGrowthUnits, Generation; refMemoryStandInFrames, Ms, LruRefusals (collision refusals included, in the next live
  frame's log; an exact pass leaves them), BudgetRefusals, LastRefusedPath (only when one was refused), Evictions,
  RequestedKeys, RequestedOverflow; refMemoryProtectionOverflow, refMemoryOverflowKind (0 none, 1 storage, 2
  protection), refMemoryChangedIdentities; refBroadphaseResolvedChecks and refBroadphaseResolvedAdmissions (0 on a
  cull-cache hit); refMeshPinRetainMs, refParticleFramesMs, refSkinningTickMs, refMemoryDemandPublishMs and
  refUnattributedMs (refs cpuMs less every named timer of the stage). profile.log adds the refsMemoryCensus* and
  refsMemoryStandIn* aggregates and "census=" and "unattributed=" in its refs line. The timers read 0 unless the view's
  detailed profiling is on.
- Not measured: the profiler's moving and still runs that the package names as its acceptance have not been run on this
  code, so nothing here says the stalls in motion are gone. Unknown until such a run: the census's own CPU cost against
  the frame rate in motion, how much of the old unnamed time was garbage collection, the resolved-bounds stage's cost
  per establishment, and how often bounds growth or changed identities put the readers on the stand-in.
- The rules above are the contract as the integrator ruled it (its rulings C.1 to C.10 of November 16, quoted in
  TestOutput/re-wave-20261029-newgen/FO76-REFS-MOTION/package/PACKAGE.md). Tests (default suite):
  ReferenceMemoryCensusPolicyTests, ReferencePlacementReachTests, ReferenceMeshDemandCensusBuilderTests,
  ReferenceMeshDemandStandInTests, ReferenceMemoryCensusOverflowGovernorTests, ReferenceMemoryCensusGathererTests,
  AdmissionKeyStemComparerTests, ReferencePlacementResolvedBoundsTests and InactiveTrimRequestPolicyTests; the renderer,
  the mesh cache and the frame-profile accumulator (Windows build only) are pinned by source contracts
  (ReferenceMemoryCensusSourceContractTests, FrameProfileAccumulatorSourceContractTests), and the view's memory policy
  wiring by none. The commit was built and tested by the Bethesda session in its own build clone (at `15f240509` with
  the Shared pin `883b8248` and its eight packages applied together; build.ps1 -Full -AnalyzerProfile Development, both
  targets, 0 errors; the default suite 42,316 tests, 32,588 passed, 0 failed, 9,728 skipped), not by the integrator; the
  Full analyzer profile was not run. Nobody has looked at the 3D view on this code.
