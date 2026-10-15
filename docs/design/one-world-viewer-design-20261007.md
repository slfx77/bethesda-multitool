# One world viewer for every game: design (2026-10-07)

Owner rulings 2026-10-07: EVERY game BMT supports (XnGine, Brotherhood of Steel, Shadowkey, Oblivion PSP, the J2ME titles,
Fallout 1/2, Tactics, Van Buren, and the NetImmerse / Gamebryo / Creation games) uses the SAME 2D / 3D viewer the
Gamebryo games use today (World tab: WorldMapControl 2D, WorldView3DControl 3D with fly/walk). Shared implements it as a
modular, customizable viewer; consumers supply their own shaders and controls. 3D appears only when the game is 3D.

Moved into the repository on 2026-10-07 from the local investigation package (evidence under
`TestOutput/gui-arena-maps-20261007/`, which is not tracked). The live state is the ledger row in
[the shared foundation ledger](bmt-shared-foundation-remainder-20261005.md#2026-10-07-additions).

## Status (BMT `521559b8`, 2026-10-07)

- S0 landed in `c5a2bdcd` (section 0).
- S1 (Shared Core contracts) is verified and uncommitted on Shared branch `bethesda/world-viewer-contracts-v1`, pending
  integration: Core.Tests and Media.Tests Full-analyzer builds 0 errors; the 74 Maps and Worlds tests pass; the only
  failures (14 Core, 1 Media) are Granny and scene classes that already fail on the branch base `2a1b5ff1` (evidence
  under `TestOutput/shared-world-viewer-s1-20261007/`). Still owed: the Shared WinUI build, the commit and the
  integration request through the mailbox.
- S2 to S8 are open. S5 closes owner GUI review items 1, 3 and 4 (2026-10-07) for Arena.
- Owner decisions recorded: D1 and D2 (2026-10-07, section 7); the strict clone and no-loss rule (2026-10-07, section 8);
  the map click rules (2026-10-07, section 9); the Arena executable and city ruling (2026-10-07, section 3).
- Build-slot priority (owner, 2026-10-07): GUI-visible work, starting with Arena in Explore Maps through this viewer,
  takes the build slot first.
- No interactive GUI launch, focus or input without the owner's explicit availability (owner, 2026-10-07): viewer probes
  and captures that open a window run in announced review slots.

## 0. Fixed first: the Explore Assets 3D viewer never had a render session (S0, landed in `c5a2bdcd`)

`AssetBrowserTab` realized its deferred `MeshSceneViewer` (`x:Load="False"` in `AssetBrowserTab.xaml`) and called
`SetScene` without `AttachRenderSession` (the only place that configures the viewport), so the viewer showed "Waiting
for the native Bethesda renderer session." forever and every Shared `NativeViewport` call was a silent no-op. True since
the pane was added (`8dc7f1f7`); every classic 3D preview in Explore Assets was affected. Fix (`c5a2bdcd`):
`RealizeMeshViewer()` attaches `BethesdaViewerRenderSession12` when the viewer is realized; the source contract
`AssetPaneSceneViewerSourceContractTests` pins that every declared scene viewer gets a session, and the Bucket-B
`ClassicLevelPreviewSourceArenaTests` opens START.MIF and MAGE6.MIF through `TryOpenGameRoot`. The same commit fixed the
Redguard map preview (owner review item 12).

## 1. What exists

- Shared Core/Maps: MapDocument, MapLayer (rasters + shapes), MapShape, MapCoordinateSpace, MapFocus, MapViewportState,
  raster inspection, budgets. WinUI/Maps: MapPreviewControl (fit, zoom, layers, inspection provider). AWE uses it; BMT
  does not.
- Shared Direct3D12: NativeViewport + INativeViewportRenderer (BMT's BethesdaSceneViewerControl already plugs in),
  NativeSceneView / NativeScenePreview (ModelDocument only, fixed Scene.hlsl), IShaderSourceProvider, ShaderCompiler,
  ShaderPipelineCache<TKey>, ShaderPassPlan (no registry; no BYOS acceptance yet).
- Shared Core/Presentation: CameraMotionMode {Orbit, Fly, Walk}, CameraMotion, CameraNavigation, ICameraCollisionProvider
  (SampleGround / SampleCeiling). NativeSceneCameraInput is bound to NativeSceneView.
- Shared docs/native-viewer-migration.md already plans: BMT as the rendering reference for a programmable world explorer;
  app-supplied shader, pipeline and binding contracts; reusable 2D map/layer presentation with 2D/3D focus.
- BMT World tab: WorldMapControl (41 files, 13.2k lines; ~5.0k generic), WorldView3DControl (33 files, 18.0k lines;
  ~7.9k generic, 8.5k Bethesda render), Camera (~1.9k generic), Core/WorldData (2.9k generic, 7.6k ESM), D3D12 rendering
  28.5k + GPU adapters 19.1k + HLSL 8.7k (Bethesda plug-in). Coupling: WorldViewData (ESM types) used by 21 App files.
- BMT classic: Explore Maps shows Level2dMapControl for classic sources (ExploreViewPolicy.UsesClassicMaps); seven Level2D
  sources (Arena, Daggerfall, Fallout MAP, Oblivion mobile JTM, Shadowkey ZMP, Tactics MIS, Van Buren EMAP).

Counts were measured on 2026-10-07.

## 2. Target

Shared Core (portable, headless-testable; mailbox claim first):
1. World catalog: IWorldCatalog -> WorldCatalogGroup -> WorldEntry (stable id, label, group, kind exterior / interior /
   level / wilderness / mission / zone, parent and children for levels, Has2D / Has3D, source identity).
2. Map document extensions: MapMarker (id, position, category, icon key, heading, label, inspection key), MapLegend
   categories with default visibility, optional IMapRasterTileSource for streamed worlds, cell-grid descriptor.
3. World scene document sharing the map's MapCoordinateSpace (2D/3D focus continuity): static geometry, placed instances
   (mesh key, transform, identity), billboards, lights, bounds, units per meter, start pose, ICameraCollisionProvider for
   walk; meshes and textures through consumer resource providers by key.

Shared WinUI host (WorldViewerHost): catalog pane with groups and search; 2D/3D switch shown only when Has3D;
MapPreviewControl grown with markers, legend, grid, cursor readout; 3D NativeViewport driven by a generic CameraMotion
input (orbit, fly, walk); extension points: INativeViewportRenderer factory per document (consumer HLSL through
IShaderSourceProvider + ShaderPipelineCache), IMapLayerRenderer for consumer 2D layers, panel providers (Settings,
Inspection, Export, toolbar), IInspectionProvider for picking. NativeScenePreview stays the default renderer.

BMT: one adapter bundle per family (IWorldCatalog + IMapDocumentSource + IWorldSceneSource?), an ESM/DMP/save reference
adapter over WorldViewData, and the Bethesda renderer plug-in (ReferenceRenderer12, terrain, water, sky; and
BethesdaViewerRenderSession12 for classic scenes).

## 3. Arena adapter (first)

Census (evidence under `TestOutput/gui-arena-maps-20261007/receipts/arena-map-census.txt`): 550 MIF (529 only in
GLOBAL.BSA, 17 only loose, 4 in both), 70 RMD; 95 MIF carry INFO (interiors), 455 do not. Groups by file family: Start;
16 numeric dungeons (39 levels); RANDOM1 (32); IMPPAL; PALACE / TOWNPAL / VILPAL 6/3/3; TAVERN, TEMPLE, MAGE, EQUIP,
NOBLE, TOWER, WCRYPT, BS 8 each; CITY / TOWN / VILLAGE 5 each, walled CITYW / TOWNW / VILLAGW 3/2/2, IMPERIAL; city
blocks BSBD 82, MGBD 80, TVBD 64, EQBD 56, NBBD 52, TPBD 52, TSBD 44; WILD.MIF + WILD001-070.RMD. Levels are children.
CITYDATA locations as a separate "World map" group, "no map linked" until city generation is solved. 2D: FLOR / MAP1 /
MAP2 rasters plus markers already parsed but never drawn (StartPoints, Locks, Triggers, Targets, door/flat voxels);
voxel = 128 units, +X east, +Z south, north unverified. 3D: ArenaSceneAssembler geometry (textured), walk collision from
voxel planes; flats later (FLAT/INNS/LOOT/STOR decode, MAP1 flat id -> .INF @FLATS, billboards, creature flats need EXE
tables); city layout is RE-gated (Ghidra-first).

Owner ruling 2026-10-07: reverse-engineer the Arena executable for orientation (display chirality and which way is
north) and the city tables. ACD.EXE v1.07 (what the CD and Steam's DOSBox configuration run) is the primary target,
cross-checked on A.EXE v1.06 and v1.04. Cities get FULL synthesis, so every CITYDATA city and wilderness opens as a real
map with placements. OpenTESArena (MIT) generation code is ported only where the executable trace confirms identical
behavior, credited in THIRD_PARTY_LICENSES; where it diverges, the executable wins. Until that RE lands, north stays
unverified, Arena keeps its separate frame in the legacy exporter (the other XnGine games took the half turn in
`ab6c535f`), and CITYDATA entries read "no map linked".

Corrections (2026-10-08): the git-ignored board `docs/backlog/game-arena.md` spoke of 21 loose numeric MIFs (21 loose, 16
of them numeric). The `ArenaRetailInstallTests` comment's 533 was right all along: it counts GLOBAL.BSA (529 only there
plus 4 also loose), and 550 is the total with the 17 loose-only files; the test now pins 533 and 70 exactly.

## 4. Per-family readiness (3D only for 3D games)

ESM games full (move onto the host). Arena: catalog + rasters + parsed placements + textured voxel 3D; gaps flats, city
generation. Daggerfall: 15,251 DLOC + dungeon grids, WOODS/CLIMATE/POLITIC, RMB/RDB objects, textured block/dungeon 3D.
Battlespire: 45 levels, placements/lights/flats, textured 3D; no 2D plan yet. Redguard: 29 worlds / 27 RGM, WLD layers,
placements, 3D. Shadowkey: 21 zones, ZMP 2D, zone scenes; tile texturing unsolved. BoS: 54 levels, no geometry decode
(.vif/.lmp; spec `docs/formats/bos-level-worlds.md`, plan `docs/design/bos-level-implementation-plan-20261007.md`).
Oblivion PSP: no level decode. Van Buren: EMAP 2D, no 3D scene. 2D only: Fallout 1/2 (.MAP), Tactics (128 missions),
J2ME (OMAP .JTM; Stormhold/Dawnstar: the geomin.dat layout, interiors generated at run time).

The paragraph above is the readiness of 2026-10-07. Arena's flats and city generation have landed since; the table
below is the state of each classic 3D game in Explore > Maps.

### 4.1 Classic 3D content in Explore > Maps (2026-10-10)

What each classic 3D game draws in the Shared world viewer, read from its scene builder and reader at BMT main. Every 3D
view has the presenter's Display settings: faithful (point-sampled) texture filtering and one switch per layer set
without alternatives. The far plane reaches twice past the scene from the start pose and nothing is fogged, so the view
distance is unlimited.

| Game | Drawn | Not drawn yet (open item) |
|---|---|---|
| Arena | Textured voxel levels, cities and wilderness (synthesized from CITYDATA); textures laid as ACD.EXE lays them, texel 0 see-through on transparent walls, edge plates, doors and platform sides; flats (ACD.EXE rules); chasm water, lava and dry pits (frame 0 of the .RCI); a ceiling layer set (`scene.ceilings`); walk collision at A.EXE's eye height | Light tables and distance shading (RE B7b), the step height and body size (stated choices until B7b), sky, fog, chasm animation |
| Daggerfall | Whole dungeons (every block of the grid) and city exteriors (one RMB block per slot, ground textured, FALL.EXE heights); FALL.EXE's B5 rules for editor markers and person flats | Interiors, climate and weather variants, night lights, terrain beyond the city grid, walk rules |
| Battlespire | Textured levels (GAME.EXE's first-match BSI lookup), solid-color planes, the 90 drawn flats (the other 2,182 FLADs are markers) | Lighting (read, unapplied: OD-6, B10), walk metrics (RE B7a) |
| Redguard | Statics, objects, flats and WLD terrain, textured; walking on the terrain | Scape and flat shading, the flat row order, walk constraints (RE B6); `.3DC` UVs; the 3dfx fxart set (OD-11) |
| Shadowkey | Terrain, sky and every resident placement | Tile textures (neutral grays); whether the mesh rasterizer keys the 0x0F0F magenta skin texel (the azra trees' fringe) |

### 4.2 Classic capture parity gate (B15, 2026-10-10)

Two checks hold `render classic-world` to Explore > Maps for one entry per classic 3D game: Arena START
(`arena/mif/START.MIF`), Daggerfall Privateer's Hold (`daggerfall/location/17/179/dungeon`), Battlespire L1
(`battlespire/level/L1`), Redguard START (`redguard/map/START`) and Shadowkey azra (`shadowkey/zone/azra`).

- Structure, exact (`ClassicCaptureStructuralParityRetailTests`, under `RUN_BUCKET_B=1` and `RUN_GPU_TESTS=1`): the test
  composes each entry through the Explore route in process (the world source, then Shared's composer restated at the
  presenter's defaults), runs the Windows build's capture as a child process at 640 x 360, and requires its receipt to
  record the same catalog, entry, document facts, composition and per-model counts, layer-set decisions, source-form
  lowering counts and composed counts. These are CPU facts, so there is no tolerance (OD-7). The test skips with its
  reason when the Windows build is missing or more than an hour older than the test build (OD-8: exe-level receipts).
- Pixels, against an accepted set (`tools/scripts/Invoke-ClassicCaptureGate.ps1`, scoring with
  `render classic-world-compare`): every accepted capture is captured again with the request its receipt records and
  compared. The comparer refuses, listing every reason (exit 2), when the entry, an input (SHA-256, by its path below
  the install root), a budget, a display setting, the request or the adapter differ, when a PNG or its pixels do not
  match its receipt, or when its control cannot discriminate: the accepted image scored against its own horizontal
  mirror must exceed the tolerance, so a mirror-imaged (chirality) regression cannot pass. Otherwise a capture passes
  when it is byte-identical or its per-pixel luma deltas ((2126 R + 7152 G + 722 B) / 10000 on the stored bytes) stay
  within the tolerance (exit 0), and fails beyond it (exit 4). The driver writes `gate.json`: per entry the verdict,
  exactness, deltas and the control's score, with the adapter, its driver version and the BMT and Shared commits.

The tolerance (OD-7: only where a GPU adapter is in the loop, and always with the control) counts pixels above 8 of 255
and allows a mean of at most 0.05, a 99th percentile of at most 1, at most 100 per million pixels above 8 (207 at
1920 x 1080) and no alpha difference. It is a stated choice: repeat captures of one request are bit-identical on the
RTX 4080 (11 consecutive same-request pairs among the receipts of 2026-10-09 and 2026-10-10; the 18 pairs that differ
straddle the landings that changed those pixels), so it only absorbs sparse nondeterminism a driver or adapter change
could bring. The smallest real change measured, Arena START gaining its flats, scores mean 0.0169 and p99 0 but 1,738
pixels above 8, so the count bound is the one that sees an object appear or vanish; the control scores a mean of 9.1 to
20.9 on the five entries. A change confined to fewer pixels than the count bound passes as within tolerance, never as
exact, and the gate receipt says which.

Accepting a new baseline. A baseline is the output directory of a driver run without `-AcceptedDirectory` (the five
entries at 1920 x 1080). After an intended visual change: run the gate against the current accepted set; the entries
the change touches fail (or pass within tolerance) with reports whose context differences say what moved, and no entry
may be refused. Then capture a new baseline with the same build and adapter, look at every image, and record the
directory and its `gate.json` in the change's notes; it is the accepted set from then on. A new adapter always needs a
new baseline, because the comparer refuses across adapters. Rerun the structural test whenever composition changes.

## 5. Slices

| # | Slice | Owner | Size | State (2026-10-08) |
|---|---|---|---|---|
| S0 | Explore Assets render-session fix | BMT | S | Landed `c5a2bdcd` |
| S1 | Shared Core contracts: catalog, MapMarker / MapLegend, world scene document + coordinate link | Shared (claim) | M | Integrated (`bb441a46`) |
| S2 | Arena adapter in Core: catalog, map document (rasters + markers), scene source + voxel collision | BMT | M | Landed (`5808d671`, `b47c5cbe`; orientation read from ACD/A.EXE) |
| S3 | Shared WinUI WorldViewerHost (catalog, 2D/3D switch, markers / legend / inspection, panel slots) | Shared (claim) | M-L | S3.1-S3.5 integrated (`43c51374`, `fba93754`); S3.6-S3.15 open |
| S4 | Generic 3D input on CameraMotion driving a consumer renderer; BMT classic renderer plug-in | Shared + BMT | M-L | S4.1 and S4.2 integrated (`fba93754`, `4fc018a7`); S4.3-S4.8 open |
| S5 | Explore Maps hosts the viewer for classic sources via an adapter registry keyed by GameProfile | BMT | M | Landed (`21a196b0`) |
| S6 | Adapters with data ready: Battlespire, Daggerfall, Redguard, Shadowkey (3D); Fallout 1/2, Tactics, Oblivion mobile (2D) | BMT | M each | All seven landed (Redguard `d0f34b51`; Battlespire, Daggerfall, Shadowkey `20948251`; Fallout 1/2, Tactics, Oblivion mobile `0616250f`); Daggerfall exteriors open |
| S7 | World tab onto the host: ESM adapter, Bethesda renderer and ESM 2D layers as plug-ins | Shared + BMT | XL, multi-cut | Open; gated by section 8 |
| S8 | RE-gated content: Arena flats and cities, BoS meshes, Oblivion PSP, Van Buren 3D | BMT | L each | Open |

Supersedes P44's "classic Level2D documents in stock MapPreviewControl" (package P44 in the local 2026-10-03 work-package
list, evidence under `TestOutput/phasef-status-20261003/`): P44 becomes S1 + S2 + S5; P45 picking becomes the inspection
provider of S4/S7. Interim: `Level2dMapControl` (`src/BethesdaMultitool/App/Controls/Level2dMapControl.cs`) always labels
its rendering as diagnostic colors in its status text, and its layer picker shows `ToString()`.

## 6. Additions (from the design investigation's final report)

- Capability: add `GameProfile.WorldDimensions` (2D or 3D); entries carry Scene3D only when a scene is decoded (gates BoS,
  Oblivion PSP and Van Buren until their scenes exist). 2D-only games (J2ME, Fallout 1/2, Tactics) never advertise it.
- Every Level2D source paints its markers into pixels today; all of them need structured markers (MapMarker).
- Shadowkey already has a zone scene builder and a ModelDocument reader with no GUI caller.
- Decisions put to the owner (answered in section 7):
  - D1: evolve Shared's MapPreviewControl and NativeViewport / NativeSceneView up to World-tab parity (the World tab is
    the acceptance checklist; AWE and NMT keep their API), or lift WorldMapControl / WorldView3DControl wholesale into
    Shared. Recommended: evolve.
  - D2: classic 3D through ModelDocument and the Shared default renderer with shader and material override hooks (one
    decode path: the BethesdaSceneRegistration readers; the legacy assemblers retire), or through BMT's
    BethesdaViewerRenderSession12. Recommended: ModelDocument.

## 7. Owner decisions (2026-10-07)

- D1: EVOLVE Shared's MapPreviewControl and NativeViewport / NativeSceneView to World-tab parity (the World tab is the
  acceptance checklist); do not lift the World tab controls wholesale.
- D2: classic 3D goes through the ModelDocument scene readers and the Shared default renderer with shader and material
  override hooks; the legacy classic assemblers and the orbit preview retire once the viewer replaces them.

## 8. Owner strict guideline (2026-10-07)

Once implemented in Shared, BMT transitions to that viewer. It is a genericized, customizable CLONE of BMT's existing map
viewer (World tab 2D and 3D); NO loss in fidelity or performance may occur during the transition. So: BMT's viewer is the
reference wherever Shared's existing pieces differ (D1 reuses Shared pieces only where they already match BMT exactly);
contracts carry everything WorldViewData and the controls use (field-by-field mapping table, gaps called out); no contract
forces copies or eager materialization BMT avoids today; the BMT switch-over (S7) is gated on fidelity captures of the
same views and on frame time p50/p99, load time and memory measured against the current World tab with the existing
profiler.

## 9. Owner decision: map click rules (2026-10-07)

The S1 contracts (Shared branch `bethesda/world-viewer-contracts-v1`, `docs/world-viewer.md` on that branch) keep three
edge-case differences from the World tab, accepted by the owner: draw and hit share the same zoom thresholds (nothing
undrawn is clickable, unlike the World tab at exactly zoom 0.05); hit radii include their edge; the hit test returns up
to 64 ranked hits whose first equals the World tab's pick, so repeated clicks can cycle through overlaps. Any further
edge-case difference from the World tab is put to the owner, not assumed.
