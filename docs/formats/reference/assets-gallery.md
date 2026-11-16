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
#   NifDdxGate.RulesVersion. Format bytes DDXConv does not map (0x43, 0x86) and Oblivion's XDDO/XDDC are declined, on
#   the tile and in the pane. TGA/BMP/TIFF/JPEG/GIF decode through Magick.NET when name and content agree (sRGB, at
#   most 4096 on an edge).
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
#   over the STATED BACKDROP, a neutral gray of scene value 0.425 that GammaAces shows as 128 of 255 (Arithmetic,
#   StatedBackdropTests), with the live blend pipelines (never as alpha); the tile's tooltip says so, and the backdrop
#   is ours, not a game's. It is used only under the default display transform every model capture starts with
#   (GpuTonemapSettings.GammaAcesDefaults with the HDR tonemap pass on:
#   BethesdaViewerPresentationPolicy.AdmitsStatedBackdrop); under a FALLOUT_VIEWER_* tonemap, exposure or bloom
#   override, or FALLOUT_VIEWER_HDR=0 (no tonemap pass: the gray would show as 108), the model keeps its refusal. Limit,
#   ours: over the backdrop the destination alpha is the clear's 1, so a DEST_ALPHA or INV_DEST_ALPHA factor (8/9) reads
#   that value of ours; no count was taken of shipped models that use them. The preview pane and Model Tools keep their
#   own backdrop. PREVIEW LIGHT (ours, not a game's: a standalone model has no cell or weather; `067a93b88`): every raw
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
#   complete texture reads and the canonical profile (NativeActorTilePersistencePolicy: 4 samples, HDR, the default
#   gamma-ACES transform) and, since `067a93b88`, a session whose selected clip, if any, is the scene's first embedded
#   clip, paused at display time zero, with no neutral or Havok pose, no pose failure or upload fallback, and no speech
#   or diagnostic: such a tile of an animated model is saved like any other (tile rule v5, which also names the new
#   preview light, so every earlier model tile redraws once; the old entries stay until Settings > Thumbnail cache >
#   Clear). A backdrop tile is stored under its own identity (marker stated-backdrop/v1) and comes back with its label.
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
