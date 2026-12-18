# Explore > Assets: thumbnails, NIF model previews, tiles, the thumbnail cache

Moved word for word from CLAUDE.md on 2026-11-11, so that it is read only when this area is worked on.
A line starting with `#` was a comment in the command list there; each heading says where its
block sat. New notes for this area go here, not into CLAUDE.md.
"Above" and "below" in the moved text mean the old single file: the passage meant may now be in
another reference file (the table in CLAUDE.md lists them).

## Notes that followed `video export` in the command list

```text
#   Gallery coverage (thumbnails wave 1, 2026-10-21; docs/thumbnail-gallery-cache-adoption.md): when Explore opens a
#   source (only then; CLI, model and scene openings read no payload) a BSA entry listed without an extension is
#   named by its first bytes (DDS texture, NetImmerse/XnGine model, a NetImmerse 4.0.0.2 .kf left Raw, RIFF audio; an
#   XnGine .SND entry is audio unread; whole-entry reads, canceled with the opening): Daggerfall's numbered ARCH3D.BSA
#   (10,251 meshes, 27 MB) and a few strays (BLOCKS.BSA FOO, BS6.BSA C, BSI.BSA CEL; two TGAs in the 2011-2-15 New
#   Vegas X360 prototype's DLC BSAs, the largest 262,188 bytes). The Morrowind Xbox BSAs list with extensions since
#   2026-10-22 (Morrowind Xbox block above), so it no longer reads their 206 and 290 MB. An Xbox 360
#   3XDO/3XDR tile relays out through DDXConv, judged by the model reader's DDX gate verdict (NifDdxRelayoutVerdict)
#   on level 0: labeled approximate and never stored when level 0 is not exact; DDX tiles key on the DDXConv build and
#   NifDdxGate.RulesVersion. Format bytes DDXConv does not map (0x43, 0x86) are declined, on the tile and in the pane.
#   Oblivion's Xbox 360 XDDO/XDDC are rebuilt into a DDS (OB-X360-XDDO, `25f9f18d4`; console-builds.md, Oblivion Xbox 360
#   textures): one tile per entry, an XDDO's texture or an XDDC set's first stored texture, exact and stored under
#   DdsThumbnailProducer.OblivionXboxRecipe; a set's other names, normal and glow maps show only where a model or a
#   world names them; a refused one is a failure with its reason, not a decline. TGA/BMP/TIFF/JPEG/GIF decode through
#   Magick.NET when name and content agree (sRGB, at most 4096 on an edge).
#   ⚠ A TGA reaches Magick.NET WITHOUT its image ID field (TGA-IDFIELD, StandardImageDecoder.WithoutTgaImageId: byte 0
#   cleared, the field after the 18-byte header left out, a TGA 2.0 footer's two offsets moved back by its length).
#   ImageMagick 7.1.2-32 to 7.1.2-35 clear the header record after reading byte 0 (coders/tga.c, ReadTGAImage; 7.1.2-36
#   clears it first) and read the field as pixels; Magick.NET 15.0.0 ships 7.1.2-33, 15.1.1 ships 7.1.2-36. A 24-bit
#   file with an ID of 3k + 1 bytes drew stored red, green, blue as green, blue, red (the Construction Set's
#   TX_Guar_Body.tga, ID 16: tan 158, 123, 93 drew 123, 93, 158, look 111), 3k + 2 the other turn, 3k moved the picture
#   by k pixels. 75 TGAs on each Construction Set disc carry an ID (70 not a multiple of 3), the only ones among the
#   staged corpus's loose TGAs (TestOutput/matrix-plan-20261116/TGA-IDFIELD/tools/tga_id_scope.py, archive entries
#   not read). The native viewer's persistent key for a stored TGA takes `|tga-id-v1` after `|tga-bmp-v1` since (a
#   stored BMP's key is unchanged). Shared's own TGA decodes (the GLB writer's tga-to-png, StaticImagePixels) still
#   hand the file to ImageMagick whole, so `mesh convert`, which resolves a Construction Set NIF's stored .tga, is
#   expected to write those 75 with the ID read as pixels (read from the code, not run).
#   ⚑ NIF MODELS in Explore > Assets (2026-10-27: `bc2b46cbf` preview, `4d59fcebc` tiles, `1d2af62bd` and `7983d86bc`
#   persistence, `79db4e8e4` model-family animation). A node NAMED .nif (AssetNifPreviewSource.IsCandidate: Model kind
#   and the extension) previews in the pane's native viewer through Model Tools' own adapter: one read of the selected
#   occurrence, bounded at 64 MiB, a NetImmerse or Gamebryo header required, then a NifBrowserService over its WINNING
#   loose folder or archive, so textures, external .mesh blobs, the canonical skeleton and the rigid sibling resolve as
#   in Model Tools > Viewer, for every NIF that viewer reads (big-endian files converted, embedded clips included); an
#   unresolved blob gives a partial preview that names the located, missing and failed counts. The viewer's Browse
#   button (a split button since `3842b1a7e`, "Load animation" before; its menu keeps "From model folder", shown only
#   when the catalog lists a KF, Load KF and Select Skyrim HKX) opens the Model animations dialog over the KF catalog
#   Model Tools lists (NifModelFamilyAnimationResolver: a skinned model, the nearest ancestor skeleton.nif naming every
#   skin bone, the .kf files under it outside nested families, at most 2,048, none when the family root holds over 8,192
#   entries; never an .hkx or .af, so Skyrim, Fallout 4, Fallout 76 and Starfield animations are not offered): a search
#   box over file names and virtual paths, each KF listed by its file name (its path below the family root when two
#   share a name), and the chosen KF bound from the model's winning source (path, size and source re-checked, 64 MiB
#   bound, no same-named fallback); with no catalog the button reports "No discovered animations available."; a new
#   selection cancels a pending load; embedded clips and the menu's manual Load KF picker are unchanged. In Model Tools
#   > Viewer the same button selects the Animation tab beside the model and focuses its new search box, which filters
#   the catalog list by relative or virtual path. The Browse routes, both search boxes and the dialog's new list are
#   read from the code (the foundation's batch used no desktop; GUI acceptance is pending). The viewer's Loop toggle
#   (`52285f1dc`; on by default, beside the timeline) repeats a clip that does not loop by itself from its start
#   and, when off, stops a looping clip at the end of its current pass; the clip's own loop, phase and frequency
#   never change (BethesdaViewerAnimationClockPolicy.AdvancePlayback). TILES
#   (AssetModelThumbnailProducer, one capture thread from the first model request): the same preparation captured
#   windowless at 96 px in straight alpha, the initial pose at time zero, equal-axis orthographic from above the
#   north-west (+Y, the model's front, toward the lower left; CreateModelThumbnailFrame). ⚠ REFUSED, the reason on the
#   tile: sky, water, an additive eye overlay, an alpha-to-coverage fallback and an active ADT material. Since
#   `067a93b88` a model whose only obstacle is a part that blends other than by SRC_ALPHA/INV_SRC_ALPHA (adding,
#   multiplying or any other factor pair; some Fallout 3 refuse piles and eggs multiply, ZERO/SRC_COLOR) is drawn opaque
#   over the STATED BACKDROP, a neutral gray of scene value 128 / 255 that the plain clamp shows as 128 of 255
#   (Arithmetic, StatedBackdropTests; 0.425 under GammaAces until the owner ruling of December 17, 2026), with the live
#   blend pipelines (never as alpha); the tile's tooltip says so, and the backdrop is ours, not a game's. It is used
#   only under the display transform every model capture starts with, the canonical one
#   (BethesdaViewerDisplayTransformPolicy.Canonical: GpuTonemapSettings.ClampDefaults, the plain clamp, for every
#   scene), with the HDR tonemap pass on (BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop); under a
#   FALLOUT_VIEWER_* tonemap, exposure or bloom override that changes it, or FALLOUT_VIEWER_HDR=0 (no tonemap pass),
#   the model keeps its refusal. Limit,
#   ours: over the backdrop the destination alpha is the clear's 1, so a DEST_ALPHA or INV_DEST_ALPHA factor (8/9) reads
#   that value of ours; no count was taken of shipped models that use them. The preview pane and Model Tools keep their
#   own backdrop. VIEWER BACKDROP (ours, not a game's: a standalone model has no cell, sky or weather behind it;
#   `f98b6758c`): the live viewer clears a raw NIF (Model Tools > Viewer, the Assets preview), one
#   classic model in the Assets preview pane (purpose ClassicMesh) and an actor to one navy,
#   BethesdaViewerPresentationPolicy.NavySceneClearColor, #1A1A2E / 255, which the plain clamp every standalone scene
#   ends with shows as #1a1a2e (26, 26, 46) (until December 17, 2026 every scene but a Fallout 3, New Vegas or Skyrim
#   actor cleared to the inverse of GammaAces instead, 0.14683776, 0.14683776, 0.21248831). The navy is the background of the compatibility page
#   npc-viewer.html (the shown pixels are not measured), in the light
#   and the dark theme alike; a classic level (its own purpose, ClassicLevel, read like ClassicMesh everywhere else)
#   keeps the near-black. No capture or tile clears to it: `render model` and `render classic-model` wrote
#   byte-identical PNGs before and after (build 16 of the Bethesda session: an opaque and an adding Fallout 3 model and
#   Daggerfall's model 21818, each run twice; TestOutput/evidence-20261116/16-viewer-backdrop-cli); only Capture Native
#   PNG, a picture of the window, shows it. Nobody has looked at it in the app.
#   VIEWER BACKGROUND SETTING (ours; owner 2026-11-17, `ea249fcbe`): Settings > Viewer background, right after
#   Appearance, sets what the live views of the navy's purposes (RawNif, ClassicMesh, NpcAppearance, CreatureAppearance;
#   BethesdaViewerPresentationPolicy.TakesViewerBackdrop) draw behind the model: the app's navy (nothing set, a choice
#   of its own and the reset), a color (the platform ColorPicker or six hex digits) or an image (PNG, JPEG or BMP,
#   copied to %LOCALAPPDATA%\BethesdaMultitool\ViewerBackground\background-<16 hex>.<ext>; at most 32 MiB and 8,192
#   pixels a side; decoded once off the UI thread at most 2,048 on its long side, managed to sRGB, the camera rotation
#   tag applied, straight alpha composed over the navy, the mip chain built in the same task; one fit: fill the view,
#   centered, cropped). Stored in workflows.json (Viewer.Backdrop.Kind absent/color/image, .Color #RRGGBB, .Image the
#   copy's name, .ImageName the chosen name), not preferences.json (Shared keeps that for theme and language); a value
#   not taken reads as absent with one log line, a kind without a usable color or copy reads as the navy
#   (ViewerBackdropSettingsStore.Parse). The color is the frame clear: the chosen sRGB bytes over 255
#   (SceneClearForDisplayColor), which the plain clamp shows as themselves; #1A1A2E gives NavySceneClearColor; every
#   byte 0 to 255 round-trips. The image is a BMT pass
#   (BethesdaViewerBackdropPass12, viewer_backdrop.*.hlsl): one full-target triangle after the clear and before the
#   scene, depth and blending off, the scene's sample count, sampled through s2 (linear clamp) with a CPU box mip chain,
#   each texel written as it is, opaque. The viewer's tone curve is fixed (BethesdaViewerDisplayTransformPolicy.Canonical:
#   GpuTonemapSettings.ClampDefaults, the plain clamp, saturate with no exposure and no bloom, for every game and
#   purpose). Owner ruling of December 17, 2026, "Nothing should be using that anymore": GammaAces,
#   pow(ACES(x^2.2), 1/2.2), ends nowhere and the mode is removed (Fallout 3 and New Vegas actors had left it on
#   December 8, Skyrim's on December 16; FALLOUT_VIEWER_TONEMAP=aces names nothing now). So no preset changes the shown
#   background; its scene values are its display values, never keyed on the transform a FALLOUT_VIEWER_TONEMAP
#   override resolves. Shared's screen background is not used: it belongs to
#   Shared's scene renderer, not BMT's viewer. Adding and multiplying parts blend over the person's background in the
#   live view as they blended over the navy; tiles keep the stated gray. NEVER READ by tiles, thumbnails, windowless
#   captures or gates: the live frame (BethesdaSceneViewerControl.RenderNativeFrame, called only by
#   BethesdaNativeViewportRenderer) is the one reader (ViewerBackdropReachTests), and under ANY FALLOUT_VIEWER_*
#   variable (the tiles' rule, NativeActorTilePersistencePolicy.HasDefaultEnvironment) the live views keep the navy, so
#   automated live captures (FALLOUT_VIEWER_NATIVE_CAPTURE_OUTPUT) are unchanged; the person's own Capture Native PNG
#   shows what the window shows; the card still shows the stored kind under such a variable. A missing or unreadable
#   image, or a failed draw (its own sentence; choosing the image again retries), shows the navy and one warning
#   sentence on the card. The model loading rings of Model Tools and the Actors preview sit on their own opaque plate
#   (SolidBackgroundFillColorBaseBrush) so they stay visible on any background. Seen in the app window on November 20,
#   2026 by UI Automation looks (TestOutput/evidence-20261116/looks/out/37-viewer-backdrop-setting-color-b40r,
#   -image-b40r): the view's corners navy (26, 26, 46) as found, #2E4A2E after a color was set and navy again after the
#   reset, an image's four colored quadrants at the four corners, and the card's choice kept after leaving Settings;
#   typing a value into the ColorPicker was left to a person's hand.
#   PREVIEW LIGHT (ours, not a game's: a standalone model has no cell or weather; `067a93b88`): every raw
#   NIF, in the preview, Model Tools, the tiles and render model, takes one rig for every game, key toward
#   normalize(-0.35, 0.6, 1) at 0.6 with ambient 0.7 (BethesdaViewerPreviewLightPolicy), so that a mid-gray texel shows
#   at or above its own value on every face the default views see (Arithmetic, BethesdaViewerPreviewLightPolicyTests:
#   top 180, north 153, west 132 of 255; the earlier key from the north-east left west faces at 42). Actors keep their
#   studio rig; creatures, world references and classic meshes the earlier key. PERSISTENCE
#   (AssetModelThumbnailPersistence, in the application's one pixel
#   store and its dependency manifests; the store's limit is Settings > Thumbnail cache below): preparation runs afresh
#   on every lookup and digests every byte it
#   consumed (NifBrowserPreparationInputs: primary, skeleton, rigid sibling or its absence, external geometry, material
#   reads; a conflicting, failed or refused step admits nothing); the identity holds the tile rule, the code identity,
#   the winning source, path, primary SHA-256, that digest, size, scale, game and texture-source order, and stored
#   pixels are served only after every recorded texture read or miss matches by content (no size or date shortcut: a
#   same-size rewrite misses, a touched file hits). Stored only from a complete preparation (every external blob found),
#   complete texture reads and the canonical profile (NativeActorTilePersistencePolicy: 4 samples, HDR, the canonical
#   transform, the plain clamp) and, since `067a93b88`, a session whose selected clip, if any, is the scene's first embedded
#   clip, paused at display time zero, with no neutral or Havok pose, no pose failure or upload fallback, and no speech
#   or diagnostic: such a tile of an animated model is saved like any other (tile rule v5, which also names the new
#   preview light, so every earlier model tile redraws once; the old entries stay until Settings > Thumbnail cache >
#   Clear); tile rule v6 (hdr-clamp; the owner ruling of December 17, 2026) redraws every model tile once more. A
#   backdrop tile is stored under its own identity (marker stated-backdrop/v2;display-gray128; v1 named the GammaAces
#   gray 0.425) and comes back with its label.
#   Any FALLOUT_VIEWER_* variable turns reads and writes off. `render model` (below)
#   captures the same frame from the command line. Accepted 2026-10-27: Fallout 3 barrel piles and Vertibird (preview,
#   tiles, reload, shutdown, disk hits after a restart) and Oblivion's bear and black bear (skeleton and head
#   companions, fresh-process disk hits; idle.kf chosen, played, paused, sought to 0.5 s, replaced). Every other game is
#   read from the code. The backdrop tiles, the saved tiles of animated models and the preview light (`067a93b88`) are
#   in code and tests (StatedBackdropTests, BethesdaViewerPreviewLightPolicyTests, AssetModelTileDiagnosticTests,
#   AssetModelThumbnailPersistenceTests; the Windows-only capture and session code by
#   ModelTileCaptureSourceContractTests; opt-in ModelPreviewFixtureRetailTests: antrefusepile05 multiplies
#   ZERO/SRC_COLOR and the storm atronach's first clip is its Embedded Idle; in all, 2 of 2). The commit was built and
#   tested by the Bethesda session in its own build clone (at `15f240509` with the Shared pin `883b8248` and its eight
#   packages applied together; build.ps1 -Full -AnalyzerProfile Development, both targets, 0 errors; the default suite
#   42,316 tests, 32,588 passed, 0 failed, 9,728 skipped), not by the integrator; the Full analyzer profile was not run.
#   Nobody has looked at them in the app and no `render model` capture of them was made. Open: other families, and that
#   look. Receipts: Multitool.Shared TestOutput/deadline-platform-20261024/bmt-assets-nif-20261027
#   (the preview) and bmt-model-tiles-20261027.
#   ⚑ CLASSIC MESH TILES in Explore > Assets (2026-11-16, `c99c29569`): a Model node named .3D or .3DC, or an ARCH3D
#   record named by its object id (44005, 44005~1), asks for a gallery tile instead of keeping the cube glyph
#   (ClassicMeshThumbnailSource.IsCandidate: by name, nothing is read). The tile is the preview pane's own scene: one
#   bounded read of the listed occurrence (4 MiB, 16 MiB for a .3DC), the pane's admission (an XnGine v2.5 to v2.7 tag;
#   a .3DC is routed by its extension and admitted only if its frame stack tiles, and is drawn at frame 0), then
#   ClassicMeshPreviewSource.LoadFromBytes, the body the pane's TryLoad runs too. A read that falls through to another
#   layer's copy than the listed one is not prepared (the comparison AssetTreeBuilder.HeadReader makes). The tile is
#   captured by the NIF tiles' producer and worker (AssetModelThumbnailProducer.RenderClassic, NpcNativeCapture12, the
#   same frame) and lit by the earlier neutral key the pane gives a classic mesh (BethesdaViewerPreviewLightPolicy:
#   normalize(0.5, 0.5, 1) at 0.6, ambient 0.4), not the raw-NIF rig above: OURS, not any game's light. PERSISTENCE: in
#   the application store under PersistentThumbnailKey (the source, the path, the winning layer, a SHA-256 of the mesh
#   bytes, the tile size and scale) with the recipe bmt-classic-mesh-tile/v6 (v6: the plain clamp, December 17, 2026) and the tile's eye, the light, the code identity and a SHA-256
#   of the drawn scene (parts with their node transforms, positions, normals, UVs, triangles, texture paths, emissive,
#   double-sided and alpha flags; generated textures with size and pixels; notes), so a palette, companion, light or reader change misses.
#   EYE (rule v2, 2026-11-24, ClassicMeshThumbnailEye): the tile looks from the default diagonal (-1, 1, 1) unless
#   another of the eight diagonals shows at least twice its front-facing projected area (single-sided classic
#   materials: a mesh authored upside down, such as Battlespire's 1CHAMTEL disc, showed nothing from above); then
#   from that diagonal, +Z still up. Battlespire 129 install-tree tiles change, Daggerfall about 1,910 (1,635 of them
#   blank before), Redguard ROB segments about 118.
#   A change to a mesh's UVs misses by itself (the stored identity hashes the drawn scene's UVs): after
#   `1369cde27` the tiles of 779 Daggerfall records draw again, no revision bump: the 766 whose plane
#   gradient FALL.EXE wraps, and 13 more below id 905 whose only change is the former unfold (12 invisible corner-0
#   shifts, and record 130; daggerfall.md).
#   Preparation runs on every lookup (a hit skips only the capture). Stored only from the admitted capture profile, not
#   over the stated backdrop, with texture reads complete and EMPTY: a classic scene is handed an empty texture plan,
#   and the looks below logged "Classic mesh tile stored" for the meshes they opened, so the capture reported an empty
#   read list there. A tile drawn over the stated backdrop shows its label and is never stored (the NIF tiles store
#   theirs since `067a93b88`). Any FALLOUT_VIEWER_* variable turns classic tile reads and writes off. DECLINED, the cube
#   kept with the reason (AssetGallery_ClassicMeshNotRead or AssetGallery_ClassicMeshTooLarge) for an entry that
#   has no supported mesh reader or exceeds the read budget (both
#   sizes named); an unreadable entry shows the ordinary no-preview tile, and a reader failure or a scene with no part
#   the model failure marker. `render classic-model` (render-and-capture.md) draws the same preparation and frame from
#   the command line. Tests: default ClassicMeshThumbnailSourceTests and ClassicModelCaptureCommandTests; opt-in
#   ClassicMeshThumbnailRetailTests (4 of 4: ARCH3D 21818, Battlespire 7ARCH.3D, ISLAND.ROB's GSWORD3A.3D and
#   BWAGA001.3DC prepare the scene the pane's TryLoad gives, with the same generated textures, parts and notes, one
#   identity for two preparations of a record and another for another record; the November 16 build declined a Redguard CD fxart mesh).
#   They passed, with the opt-in classes that reach the classic mesh preview and the model tiles (32 of 32) and
#   ThumbnailCoverageRetailTests (24 of 24), in the Bethesda session's own build clone (at `f127b86fb` with the Shared
#   pin `7728388c`, this package and `9efa57534` applied together; build.ps1 -Full -AnalyzerProfile Development, both
#   targets, 0 errors); the Full analyzer profile was not run. No test runs the capture or the store. SEEN in the app on
#   November 16 by a UI Automation look of the Bethesda session on its own process (pictures by PrintWindow), with the
#   Windows exe of that clone's build 7, the code committed as `c99c29569`
#   (TestOutput/evidence-20261116/looks/out/07-classic-mesh-tiles-df-t8, -bs-t8, -rg-t8, -rg-rob-t8): Daggerfall record
#   21818 (ARENA2\ARCH3D.BSA, opened as the install: "DAGGER - 13,842 file(s)"), Battlespire 7ARCH.3D (GAMEDATA\3D.BSA,
#   opened as the install: 6,030 files), Redguard BWAGA001.3DC (the 3dart folder) and GSWORD3A.3D (ISLAND.ROB): for each
#   the tile drawn in the gallery, the log line "[AssetBrowser] Classic mesh tile stored: <name>." and the preview pane
#   drawing the same mesh ("<name> · 2 nodes"), one picture showing both. The same logs hold
#   "Verified classic mesh tile disk hit" lines for other records whose tiles an earlier opening stored (90 Daggerfall,
#   3 Battlespire), and the log of an earlier look at the Daggerfall 1.0 CD opened at its install root
#   (03-disc-detection-df-dfcd-t3, whose picture shows its gallery with drawn mesh tiles) holds 20 stored and 47
#   disk-hit lines; none of these was a step the looks checked. Not seen: the 3dfx tooltip on the Redguard demo's or the
#   CD fxart's meshes. Not measured: the time a tile takes (a disk hit still reads and decodes the mesh and its
#   companions). Not compared: a tile with its preview, beyond that one picture each.
#   Redguard v4.0/v5.0 fxart meshes now use the same tile and pane preparation, with pose zero and named
#   TEXBSI companions. See redguard.md, Redguard 3dfx meshes in Explore > Assets.
#   ⚑ MODEL PLACEMENT LINE in the preview of a Daggerfall model (2026-11-19, `574b5fb8f`; the count and its rules:
#   daggerfall.md, MODEL PLACEMENT COUNT): the preview's status line ends with one sentence, "Never placed by the game's
#   blocks." (21818) or "Placed by the game's blocks 862 times (interiors)." (1000), and beside it, only with that line,
#   an Info button (AutomationId Assets.PreviewPlacementInfo, named "Where the game places this model", at least 24 by
#   24 epx) whose tooltip, help text and flyout on invoke give the counts by kind, the records in dungeon lists the game
#   never loads, the number of blocks with the first three names, for 41506 and 41508 "FALL.EXE's code also loads this
#   model by number.", and "Counted in BLOCKS.BSA. Quest files, saved games and the models the program loads by number
#   were not searched." (the ModelPlacement_* strings, DaggerfallModelPlacementText). The note is asked for after the
#   mesh has loaded, on the preview's worker (ClassicMeshPlacementNote), so a failed or absent count leaves only the
#   line out, never the model; a gallery tile never asks for it, and neither a tile badge nor a filter is offered (7,764
#   of ARCH3D's 10,237 ids are never placed: three tiles in four). A source pin
#   (AssetNativeDocumentPreviewSourceContractTests) keeps the pane's ban on Expanders and notes lists and allows exactly
#   this one flyout. Not yet looked at in the app window: the button and its flyout as drawn, and the first selection's
#   wait while BLOCKS.BSA is counted.
#   ⚑ MAP FILES outside an installed game in Explore > Assets (2026-11-11, `d7d77feea`; owner rules 2026-10-27 and
#   2026-10-28): a map file the 2D pane opens shows only the Open in Map Viewer card (provisional until the 2D load
#   finishes; a file it cannot open keeps its own preview). Exception: an Arena .MIF level or compressed .RMD
#   wilderness block keeps its 3D preview with the compact button; one the probes do not build (a raw city quarter, a
#   failed assembly) shows the card (or the no-preview line once the 2D pane refuses it) and is not re-probed while
#   selected. Inside an install nothing changes (a world entry's file is a card). Code:
#   Core/AssetBrowse/AssetPreviewRouting.cs (KeepsArenaLevelPreview, WhenProbesDecline, AfterReresolve, RoutesAgain),
#   AssetLevel2DOpenStates.cs, AssetMapTarget.cs; App/Tabs/AssetBrowser/AssetBrowserTab.Preview.cs (ShowNoPreview,
#   ShowMapTarget, RefreshMapTarget). Qualified by the foundation: both builds, 155 focused and nine original-game
#   cases, and START.MIF's textured top-view export; `4068a44ff` closes the map disposal and source-close retention
#   defect its review found (44 focused cases, both builds); the card, the first draw, rapid replacement and window
#   close are not yet checked in the GUI.
#   EXPLORE OPENING ORDER (2026-11-13, `bf0429562`, `0566089ae`, `7212c7928`, `d3eeea031`; Read at HEAD): an
#   opening still mounts the whole source and builds its asset tree off the UI thread before records load
#   (BethesdaBrowseSource.Open in ExploreTab.OpenSourceAsync, logged "Source mount and asset enumeration
#   completed"; AssetTreeSelection still builds its check ownership on the UI thread at attachment), but the
#   native tree and gallery are projected only when Assets is shown, at the opening or on the first visit
#   (AssetBrowserTab.EnsureAssetsPresentation: once per source, synchronously on the UI thread, so that visit pays
#   it; logged "Assets presentation prepared"). Maps never asks for it; a file reveal (a quest's movie or file
#   link) prepares it first and selects the file after. ⚠ A projection failure on a later visit hides only the
#   Assets columns until the source is closed or reloaded (no retry in between; Maps and Records stay); with
#   Assets shown at the opening it fails the opening, as before. BA2 READERS: in a source planned as a Data
#   folder (plugins found at the folder or in its Data folder, or a recognized file chosen), every top-level .ba2
#   with BTDX magic (a four-byte probe at mount, GameFileSystem.AddArchives) is leased from
#   ArchiveHandleRegistry.Shared, the registry NifBrowserService and the other viewer readers lease from, so one
#   parse and one mapping serve both while either holds a lease; the browser releases only its own lease, and a
#   changed length or time reopens the archive. A cold BA2 still parses at first touch. A .ba2 opened by itself
#   and a folder with no plugin keep private readers. ⚠ BSA readers stay PRIVATE (nameless Xbox Morrowind
#   listings depend on sibling files the registry's identity does not cover), and so does a BSA named .ba2.
#   Explore > Data's Raw View tab of an ESM (a memory dump stays eager for its coverage overlays) builds its hex
#   region index on first selection or an offset jump (HexViewerControl.EnsureDataLoadedAsync) and its rows and
#   filters on first selection or before extraction (SingleFileTab.EnsureDeferredRawFileTable; a failure says
#   "Could not prepare the Raw table." and the next selection retries); the completion status counts the ESM's
#   main records, not rows. Integrator results (docs/complexity/lazy-assets-presentation-,
#   browse-shared-archives- and lazy-raw-callable-cost-20261113.json, lazy-raw-table-callable-review-20261113.json):
#   affected builds pass, 54 focused cases for the BA2 sharing and 24 source-wiring cases (not runtime GUI
#   behavior) for Assets; GUI lifecycle and matched startup timing are open (browse-shared-archives: "no measured
#   startup improvement or parity with profiler claimed").
#   LAZY GALLERY SOURCE (`9280bb8e0`, adopted on Shared `36fa3c9f` by `59183bf79`; the first packages
#   toward the owner's recursive listing, a game's root listing all of its assets; they add no box and list exactly what
#   was listed before): the gallery's items source is a LazyTileCollection (Core/AssetBrowse): a tile is made when the
#   item view first reads its row, and the same tile is returned on every later read. Nothing a user normally sees
#   changes (the same items, order, counts, checks, previews and thumbnails; read from the code); it matters only when a
#   folder lists far more files than are shown. The collection's contract: Count is the number of listed rows, made or
#   not, and the indexer makes a row's tile through the tab's cache on its first read; the enumerator yields every row's
#   tile in display order, making the ones not made through the same cache (each is the instance the indexer returns,
#   none is made twice), so enumerating makes every tile, and a publication during an enumeration makes its following
#   step throw, the step after the last row included (since `59183bf79`; at `9280bb8e0` it yielded only
#   the tiles made so far and made none); IndexOf and Contains make nothing (constant time for a tile the indexer or the
#   enumerator returned under the current order, else one scan of the order; -1 unless the order lists the tile's node
#   with this very instance cached), and the mutators and CopyTo throw; the collection belongs to the UI thread
#   (publication, the indexer, IndexOf, Contains and each enumeration step refuse another thread; Count does not check).
#   LINQ's list fast paths bypass the enumerator: ElementAt, and Select followed by ToArray, ToList or Count, read Count
#   and the indexer and make tiles; a typed ToArray or ToList calls CopyTo, which throws. Shared at `f3514155` (build
#   24) had two readers that enumerate a source: ThumbnailGallery.ContainsCurrentTile, reached by this gallery (a check
#   click, a context menu), which got the made tiles, among them the tile it asks about; and
#   TableState.MeasureSourceContents, which this gallery does not reach: it reads a source only for a column whose
#   header carries a SortProperty, and this gallery's headers carry none, so a double-clicked Details column separator
#   measures the header and the realized rows, at both pins and with either package. Shared `36fa3c9f`, which
#   `815fda9f3` pins and build 26 built, asks membership (ContainsCurrentTile, from a check click,
#   a context menu or a table row's check) through the collection's IndexOf and one read of the row it returns, compared
#   by reference (TableSourceItems.ContainsReference; it enumerates only when that row holds another instance, which
#   this collection never returns), and reconciles removed rows only on Remove or Replace, which this collection never
#   raises: no Shared reader this gallery reaches enumerates the collection (read from Shared's code). Since
#   `59183bf79` the gallery sets ThumbnailGallery.MeasuresUnrealizedRows to false: nothing changes
#   today, since the fit never reaches this gallery's source; it keeps a fit from enumerating the lazy source if a
#   sortable header is ever added. The one visible difference: when a loader fails to drain at disposal, the gallery
#   empties before the window closes (before `9280bb8e0`, it kept its tiles). No tile is made after the gallery has
#   published its empty order; a row first read while the tab is disposed keeps the shown actor branch. Debug lines (the
#   GUI log's [DBG] lines) count the made tiles:
#   "[AssetBrowser] Gallery tiles made (published|after layout|made): <made> of <listed> listed; <n> enumerated." after
#   each publication, after layout and each time the count reaches a power of two from 256, <n> being the enumerations
#   begun (the field since `59183bf79`; before, the line ended at "listed."), and
#   "[AssetBrowser] Gallery listed <n> item(s) for <name> in <ms> ms." at each scope change: they tell lazy from eager,
#   since the status line counts the projection, not the view, and whether anything walked the list. The status line's
#   UI Automation id is Assets.Images.Status (before `9280bb8e0`, its x:Name AssetGalleryStatusText served as the id).
#   Measured on build 21's program, before the lazy list (look 19-gallery-peers, the result.json files of
#   TestOutput/evidence-20261116/looks/out/19-gallery-peers-big-e1 and 19-gallery-peers-small-e1): in the Thumbnails
#   view, with 50,000 files in one folder the gallery's List element exposes 114 children to UI Automation (684
#   descendants; 110 children after a scroll to the end) and ScrollPattern.VerticalViewSize reads 0.0738; with 10 files,
#   10 children and 100 (not scrollable). So the stock automation peer exposes the realized containers only, and a UI
#   Automation walk does not make every tile; the Details view was not measured. No matrix cell changes: the cell texts
#   that mention browsing (the summary's "Every game below can be browsed in the app" and the actors notes of Arena,
#   Daggerfall, Battlespire and Fallout 1 and 2, "browse with tiles") stay true. Tested by LazyTileCollectionTests,
#   AssetGalleryUnloadedValuesTests and AssetGalleryLazySourceContractTests (default suite). `9280bb8e0` was built and
#   tested in the Bethesda session's commit build 24 together with OPEN-WORDS, FO76-BATCH-REBUILD and a test file of the
#   Foundation session, none of them committed from that build: 0 errors; the three diagnostics on touched lines are all
#   on OPEN-WORDS's lines (AssetsCommand.cs, ArchiveProbe.cs), none on this package's; the opt-in AssetBrowse namespace
#   (real data) 1,421 passed of 1,423, 2 skipped, and the fourteen other opt-in groups 0 failed; the default suite
#   44,069 tests, 34,149 passed, 1 failed, 9,919 skipped, the one failure outside this package: a test of
#   NifBrowserSiblingMeshArchiveTests listed a temporary file of XnGineBsaArchiveTests in the shared temporary folder,
#   which was deleted before its length was read (FileNotFoundException), and that class passes five of five when run
#   alone (build-24.log, touched-24.txt, tests-24-summary.txt, tests-24-reruns.txt).
#   `59183bf79` was built and tested in the Bethesda session's commit build 26 together with OPEN-WORDS (committed
#   before it from the same build); FO76-BATCH-REBUILD (not in its history); the Foundation session's test changes (not
#   in this commit): 0 errors; no diagnostic on a touched line; the opt-in AssetBrowse namespace (real data) 1,423
#   passed of 1,425, 2 skipped, and the fourteen other opt-in groups 0 failed; the default suite 44,072 tests, 34,153
#   passed, 0 failed, 9,919 skipped (build-26.log, touched-26.txt, tests-26-summary.txt).
#   Nobody has looked at either change in the app window.
```

## Notes that followed `render npc` in the command list

```text
                                            #   ⚑ SETTINGS > THUMBNAIL CACHE (Shared SettingsView, `4a1bfc90e`, Shared
                                            #   a4fabf5be): the page shows Appearance, Language and the shared cache
                                            #   section over ApplicationThumbnailStorage.Thumbnails, the one pixel store
                                            #   of DDS/DDX tiles, movie posters, model tiles and actor tiles (in use, a
                                            #   limit of Off or 16 MiB steps to 16 GiB, 512 MiB by default, Clear, the
                                            #   folder, Open folder; measured again each time Settings is shown). At the
                                            #   limit nothing is evicted and nothing new is saved: tiles are drawn while
                                            #   shown and drawn again when a recycled tile returns (an actor tile counts
                                            #   ActorTileRefusal.StorageFull, Off StorageOff). The actor tile manifests
                                            #   and poster descriptions are the owner's companions
                                            #   (ThumbnailCacheCompanion): Clear and Off empty them with the pixels, and
                                            #   they are not counted against the limit. The Assets filter menu's Clear
                                            #   runs the same owner Clear. ⚠ A folder whose limit is not 512 MiB (Off
                                            #   included) makes builds from before this change draw without storage
                                            #   until 512 MiB is set again. GUI acceptance is open.
```

## Include subfolders

Include subfolders (the box in the gallery's status row, beside the count; on by default, remembered as
`Browser.Assets.Images.Recursive`, written only when the user changes it; `eb0cf139e`): a folder lists
its own files, then each subfolder's, depth first in tree order; off is the folder's own files, always the first rows of
the on list. Folders are never items. A container (an archive, a disc image, an installer set) and a plugin are one item
each; their contents are listed only when opened, and an install's archives are layers, so an install's root lists every
asset (Fallout 3 Steam: 159,163). Search, the type filter's counts and the Details sort work on what is listed. The
Details Folder column (the file's source-relative folder; the root's files sort first ascending) shows while subfolders
are included and the source root has a subfolder. Toggling lists the open folder again and keeps the tree selection and
the preview. A search or Details sort of a listing above 10,000 rows (AssetGalleryRequest.SynchronousRows) runs off the
UI thread: the click returns at once, the list keeps what it showed until the new order is published, and the newest
request wins (an older result is never published). The sort's keys are read once per listing (AssetGalleryOrderIndex:
each compared text a dense natural rank, sizes and dates as numbers, the made tiles' decoded sizes and durations passed
with each request), and the result is exactly the order of the synchronous comparison sort, which a listing of at most
10,000 rows still uses. The search is Shared's own match over the listing, in parallel parts above 32,768 rows. Each
finished request logs "Gallery order made (search|sort): rows; ms to start, ms off the UI thread, ms to publish"
(Debug). The count line's first number is what the list shows, so it never disagrees with the list during a request, and
the line is a polite live region. The stock GridView's automation peer exposes the realized items only (look
19-gallery-peers, 2026-11-17: 114 children of 50,000 listed), so a UI Automation walk makes no extra tiles.

November 17, 2026, trial build 30t, the main session's machine (20 logical processors), the order-index benchmark
(AssetGalleryOrderBenchmarkTests, 505,630 synthetic rows shaped like Fallout 4's root): index build (keys and ranks)
530.6 ms; first sort (Name ascending) order 3.3 ms, 533.8 ms with the build; Name descending 4.3 ms; Type 287.4 ms; Size
descending 132.7 ms; the old comparison sort, Name ascending, 811.3 ms.

The gate, read with the display on by our scripted look on build 35's program, which carried the package before its
commit (TestOutput/evidence-20261116/looks/out/24-asset-recursive-fallout4-x1; no build process ran): Fallout 4's Data
with the box on, 505,630 files prepared in 18.6 s; the Type sort laid out 363 ms after the click, the Name sort 98 ms, a
one-letter search 251 ms (8,000 rows), each under the limit of 1,000 ms, and each click returned within 100 ms (4, 1 and
69 ms).
Seen in the app's window on build 36's program with the display on (November 17, look 24 fallout4, chain x6): with
Include subfolders on, Fallout 4's Data root lists 505,630 files, and a click on the Type column, a click on the Name
column and a one-letter search held the window for 5, 4 and 10 ms and were laid out after 394, 99 and 168 ms, with no
build process running; the same look seven minutes earlier (chain x4) read a search that held the window for 102 ms,
over the gate's 100 ms, and ended inconclusive; the owner has not seen it.

## Models read in place inside a container (NESTED-ARCHIVE-PREVIEW)

A verified Morrowind installer set (data1.hdr, read as a file system since `ff26534e0`) serves its models and textures
from named BSAs read in place inside its cabinets; the layer label is the set's path, `!`, then the member
(`...\data1.hdr!Data Files\Morrowind.bsa`, NestedArchiveLabel), and no such file exists. Until this change the preview,
the gallery tile and `render model` opened every winning layer that was not a directory as an archive file, so each of
those models failed with "Could not find file '...data1.hdr!Data Files\Morrowind.bsa'" (look 111, build 69: guar.nif's
tile and preview). The route now takes the winning layer's kind (AssetNifModelSource): a loose root and an archive file
keep their routes; a member read in place prepares through NifBrowserService.CreateFromMountedContainer, whose scene
names no texture path and carries a texture plan of one MountedContainer mount (AssetSourcePlan.ForMountedContainer):
each reader reopens the container's own mount (GameFileSystem.OpenArchive) and resolves a texture where and in the order
the asset tree does (the set's loose Data Files, then its BSAs alphabetically), under the GPU resolver's usual Morrowind
rule (a .tga or .bmp name reads its .dds spelling first). The plan's stat is data1.hdr's (the cabinet volumes are not
stated, the registry's limit for the set), and the tile identity writes the plan's mounts for such a scene only, so
every other stored tile keeps its key. The tile producer keeps a plan the preparation carries (`??=`).

Measured on the six sets (NESTED-ARCHIVE-PREVIEW/tools/nested_census.py and nested_textures.py, read-only, headers and
compressed chunks only): no set holds a loose model or DDS in Data Files (the three base CDs hold 11 .tga splash
screens), so every model and DDS they list is in a nested BSA. A texture-name scan of every model (ASCII names ending
.tga, .dds or .bmp; an approximation, not a NIF parse), counted as distinct leaf names: on both Tribunal CDs 67 of the
515 names Tribunal.bsa's 621 models carry are absent from Tribunal.bsa and read from Morrowind.bsa, and 28 more are in
both, where the mount's order serves Morrowind.bsa's copy (20 of the 25 files they read differ from Tribunal.bsa's
bytes); on the Bloodmoon CD 76 of the 492 names in Bloodmoon.bsa's 901 models are read from Morrowind.bsa, and 11 names
in Morrowind.bsa's models are in both, where Bloodmoon.bsa's copy is served (all 11 byte-different). That order (BSAs by
file name, as the Steam Data Files mount reads them) is BMT's, kept by owner call 7.3; Morrowind.exe searches
Morrowind.bsa, then the [Archives] list, from the last hit (morrowind-engine.md). The 2002 CD's guar.nif is
byte-identical to the Steam one (451,155 bytes). Not yet looked at in the app (November 30).

## Failure text names files inside the opened source (ASSET-FAILURE-PATH)

A reader's failure shown in Explore > Assets or in Model Tools names a local file inside the source the person opened,
never by its drive path. Look 111 (build 69, D6) saw guar.nif's tile and preview read "Could not find file
'C:\...\data1.hdr!Data Files\Morrowind.bsa'." with the whole drive path, because the message was shown as the reader
wrote it. The rule is SourcePathDisplay.Shorten (Core/Vfs, pure, nothing read from disk): the opened source's own path
(AssetBrowseSession.SourcePath; in Model Tools the opened folder or archive), where it begins a path in the text (after
a `\\?\` prefix too), becomes the source's last name, the name its tree's root shows (`Data Files\meshes\r\guar.nif`,
`data1.hdr!Data Files\Morrowind.bsa`), as the Daggerfall quest pages name `ARENA2\COUNT.DAT` (DaggerfallQuestGamePath);
any other absolute path (a drive, UNC or `\\?\` path) becomes its last name, and a nested label (NestedArchiveLabel)
the container's last name with its member. Paths compare without case on Windows, ordinally elsewhere, either
separator matching either. The source matches only as a whole name: a sibling whose name goes on past it (`Data
Files2`, `Data Files (copy)`, `Data Files.old`) is another path, named by its last name. A `!` is a nested label's only
after a container file's name (one with an extension) and before a member, so a folder whose name holds one
(`C:\Games!\Data`) is a folder. A path in quotes ends at its closing quote; one without quotes ends at a line break, a
quote, a character no Windows name holds, or a space after which no separator follows (or after a name with an
extension, or at a sentence's end); the words after a path are kept. An apostrophe followed by a letter, a digit or a
separator is part of a name (`O'Brien`, `Baldur's Gate`), never a closing quote. Known limits: a path without quotes
whose last folder has no extension, followed in the same sentence by a relative path (`C:\x\Data has no
textures\y.dds`), loses the words between from the shown text; an apostrophe that ends a word inside a quoted name and
is followed by a space (`Hitchhikers' Guide`) closes the quote there, leaving the folders after it; a `\\?\UNC\` path
inside a UNC source is named by its last name only. None of them shows a folder above the source or the drive.

Routed through the rule: the Assets preview's failed model line (AssetPreview_ModelUnavailable; under the map card the
line stays "No 3D preview." and the reason goes to the log as before), the movie, sound and song failures, the player
failures, the palette failure, the export status and its per-file errors, the Shadowkey preview failure and the quest
link relay's failure; an FM song's refusal (AssetMusicSource.FmRefusal: the install's DAGGER folder by its last name,
in the Assets pane and in a DMUS record's music control); a model tile's failure marker, NIF and classic mesh
(AssetModelTileDiagnostic.RenderFailed, ClassicMeshThumbnailSource.Unprepared with the source); a Daggerfall quest
page's reasons and fault (last names, as the page names its sources); the Details view's Source tooltip (the layer's
path inside the source, `Data Files\Morrowind.bsa` or `data1.hdr!Data Files\Morrowind.bsa`; the cell keeps the layer's
last name); a family animation that fails to load in the Assets pane (passed to the viewer as an IOException carrying
the shortened message); in Model Tools the folder scan, source, model, KF, GLB export, PNG render and native capture
failures, the model family's provenance text, each Animation row's source and the selected KF's line (the row keeps
the whole label for the load's identity check), and the batch converter's row status.

The log keeps every message the window shows shortened: the panes' ShownMessage helpers log one they shortened (Info,
"[AssetBrowser] Shown without its local paths: ..." and "NIF Viewer: shown without its local paths: ..."), a tile's
failure is logged whole by the tile producer (Warn, NIF and classic mesh), the quest page's host logs each reason its
page shortened (Info, "[Quest] ...: shown without its local paths: ...") and a fault whole (Warn, as before), an FM
song's missing driver data is logged when the song is read (Info, "[AssetMusic] ...: no FM driver data: ..."), and Model
Tools' scan and KF failures and the batch converter's errors have their Warn lines. A layer's label shown as a name (the
Source tooltip, the Animation rows, the provenance text) is not a failure and is not logged.

Left as they are, pending or by lane: Explore's Source box and install line (pending: the not-done list of 9359e785b,
whose rule is that only paths the game data itself specifies belong), Model Tools' path boxes and its Texture sources
line (input boxes and a list of the person's and the auto-discovered texture archives, not failures; pending under the
same rule), the music export's written path (the person's chosen output), the WebView2 start failure (a runtime fault,
pinned by NativeBethesdaViewerHostSourceContractTests), the native renderer's fault text, the scene viewer control's
own text for a KF the person picks with Load KF (BethesdaSceneViewerControl.Animation.cs, "KF load failed: ...", which
can name that file's drive path: the Foundation session's motion lane), Explore > Maps, and the declines of decoders
that read bytes (no file is named).

Measured on look 111's app logs: on build 69 the six installer parts logged 1,286 tile failures, every one naming the
drive path; through a line-for-line Python port of the rule with each part's opened source, none does, in three texts:
1,099 x `Could not find file 'data1.hdr!Data Files\Morrowind.bsa'.`, 126 x `...Tribunal.bsa'.` and 61 x
`...Bloodmoon.bsa'.` (TestOutput/matrix-plan-20261116/ASSET-FAILURE-PATH/tools/look111_messages.py). Look 111's rerun
on build 71 (November 30, 2026) logged no model failure, so no shortened failure has been pictured in the app yet. The
window code of 8889a3c31 passed an exception's message to 18 shown-text statements as it was;
AssetFailurePathSourceContractTests finds none after. Tests (default suite): SourcePathDisplayTests,
AssetFailureTextTests, AssetFailurePathSourceContractTests and the Animation row's pin in RowAccessibleNameRatchetTests.
