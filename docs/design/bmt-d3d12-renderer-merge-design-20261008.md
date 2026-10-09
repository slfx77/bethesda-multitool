# BMT's D3D12 renderer and NativeSceneView merged into Shared's one native renderer: design v2 (2026-10-08)

Revision 2 of `DESIGN.md` in this folder, which is kept unchanged as v1. Read-only design: nothing was built, run or
edited outside this folder. Line counts were measured on 2026-10-08 on BMT main (`2abb9be4`, working tree dirty with
the Daggerfall exterior work) and on canonical Shared main (`bd4c32ae`); BMT's pin moves from `4a1fc454` to `bd4c32ae`
in a landing now running. Anything not read directly is marked (inferred).

## Changes from v1

- The model changed. v1 had BMT's renderer replace `NativeSceneView`'s internals behind a facade. The owner's answer of
  2026-10-08: "The renderer should adopt NativeSceneView's API alongside its own. The end result should be a more
  robust combination of the two." v2 designs one merged renderer with both API surfaces first-class and the better
  mechanism chosen capability by capability. New: section 2.2 (the capability merge) and 2.3 (the object model).
  Rewritten: sections 0, 2, 4, 6 and 7. The gates of section 5 now apply in both directions to the merged
  implementation.
- Decided by the owner: Q6 (classic worlds first), Q9 (ESM input through the shared chunk contract, gated) and Q14
  (profiler and baseline memory cap). Recorded in section 0 and applied throughout.
- Re-derived under the combination model and open again: Q1 to Q5, Q7, Q8 and Q10 to Q13, plus four new questions
  (Q15 to Q18) that the merge raises. Section 6.2.
- Corrections: the interim `SceneUnits.Unknown` composition never landed anywhere (a local diagnostic edit, reverted
  the same hour); the actual fix is the foundation's `04edf8e0`, now on canonical main `bd4c32ae`. BMT's pin moves to
  `bd4c32ae`. Section 3.2 records the foundation's source-space input as a `NativeSceneView`-side mechanism the merged
  renderer keeps.
- Kept from v1 and still valid: the inventory (section 1), the classic adapter facts (3.0), the decode path, materials
  and per-game shader rules (3.1, 3.3, 3.4), the instruments, measurements and gate tables (section 5). Headings of
  sections whose content changed carry "(v2)".

Evidence base: files read directly, the parity matrix (`TestOutput/world-viewer-s3s4-design-20261007/parity-matrix.md`,
read on BMT `521559b8`), Shared's documentation, and six read-only inventory passes (the reference renderer and GPU
infrastructure, the World tab control, the terrain, water, sky and lighting subsystems, Shared's native scene stack,
the classic scene and NIF viewer paths, the capture and profiler instruments). What remains is listed in section 7.

Five findings shape the design more than the rest (unchanged from v1 except the last sentence):

1. The profiler capture does NOT reuse the live frame body: `WorldView3DControl.SceneCapture.cs`
   `CaptureSceneCoreAsync` (lines 396 to 1328) is a second copy of `RenderFrameD3D12` (`Frame.cs:1047`) that shares only
   helpers (`CameraRelativeSceneRendering` at `Frame.cs:262`, `SnapToRenderOriginGrid`, `BindAtmosphereConstants`,
   `RenderSky`, `RecordSunShadowPass`, `ResolveTonemapSettings`, `ResolveSceneAtmosphere`). The 2D top-down provider
   (`TopDown.cs`) drives the live terrain, reference and water renderer instances directly and changes live state
   (worldspace, throttling, hidden categories) while doing so. "The capture is the live renderer" therefore needs one
   frame body before anything moves (slice R1).
2. The atmosphere constant buffer (`AtmosphereConstants`, b3) is a private struct nested in `Frame.cs` (about line
   2251); its layout (`Atmosphere/AtmosphereConstantBufferLayout.cs`) mixes generic registers with Bethesda-named ones
   (`uGrassSunColorScale`, `uSkyrimDirectionalAmbientRow0..2`, `uDirectionalAmbientMode`).
3. BMT has no neutral material record: renderers consume `RenderableSubmesh` (531 lines), which mixes geometry, texture
   paths, NIF blend bytes and per-game fields (Oblivion hair/skin/eye, Starfield, SpeedTree, sky type). The existing
   abstractions (`Rendering/Abstractions/IWorldRenderer`, `ITerrainRenderer`, `IWaterRenderer`, `IReferenceRenderer`,
   `ICellGridRenderer`, `INavMeshRenderer`) are backend-neutral but take ESM types (`CellRecord`, `WaterAppearance`,
   `WorldRenderCache`, `BethesdaGame`).
4. Shared's current renderer creates one `NativeViewport` per source request (`Scenes/NativeSceneRequest.cs:151-165`),
   recompiles `Scene.hlsl` and rebuilds its pipelines per adopted scene (one `ScenePipelineResources` per
   `SceneRenderer`, `SceneRenderer.cs:307`), draws one `DrawIndexedInstanced(..., 1, ...)` per node and primitive with
   no instancing (`SceneRenderer.cs:731`), and keeps CPU-posed vertices in per-instance upload-heap buffers. Its
   strengths lie elsewhere: input ownership and leases, an explicit state machine with presentation proof, hard budgets,
   explicit admission, raster inspection, reproducible capture state and the broadest probe coverage in the program.
5. The owner already named BMT the rendering reference on 2026-09-28 (Shared `docs/native-viewer-migration.md:302-349`)
   with an ordered plan: extract BMT's device, resource, pipeline, pass and world-residency machinery into Shared;
   define application-supplied shader, pipeline and binding contracts with game shader families kept in adapters; run
   an actual BMT path through it; then adopt in AWE with the standard material path as the default. v2 makes that plan
   concrete under the 2026-10-08 ruling that the result is a combination of the two renderers, not a replacement of one
   by the other.

## 0. Owner direction and decisions (v2)

- 2026-10-08, in order: "the 3D viewer should be using BMT's D3D12 implementation, which is to be genericized /
  parameterized and moved to Shared"; "BMT's renderer should become / replace NativeSceneView"; and, answering v1,
  "The renderer should adopt NativeSceneView's API alongside its own. The end result should be a more robust
  combination of the two."
- Reading: Shared gets ONE native renderer. It is not a facade over BMT's renderer and not a second renderer beside
  `NativeSceneView`. Two API surfaces are first-class on it:
  - the scene surface: `NativeSceneView`'s public API (`NativeSceneInput`, `NativeSceneAppearance`,
    `NativeScenePreparationOptions`, `NativeSceneLimits`, snapshots and states, capture, camera input, picking and
    selection outlines, collision providers) and its probes;
  - the world surface: BMT's renderer API (the world renderer and plug-in interfaces, streaming, the World tab's
    features).
  Where the two implementations differ, the merged renderer uses the better mechanism, chosen capability by capability
  in section 2.2, and a capability that exists on one side only is reachable from the other surface through its own
  API. Every current consumer (BMT's World tab and previews, the world viewer, AWE, NMT) ends on the merged renderer.
- Owner decisions of 2026-10-08:
  - Q6: classic worlds first. R7 follows the merged core directly; moving `NativeSceneView`'s existing consumers (R6)
    waits until the foundation agrees.
  - Q9: ESM world input goes through the shared `WorldSceneDocument` chunk contract, accepted only if gate A's
    load-time and memory limits hold.
  - Q14: for profiler and baseline runs only, the private-bytes cap becomes each world's measured peak plus 25 percent,
    recorded in each receipt; the commit-headroom and physical floors stay.
- This refines decision D2 (`docs/design/one-world-viewer-design-20261007.md` section 7): classic 3D still goes through
  the ModelDocument scene readers (one decode path), drawn by the merged renderer. `NativeWorldScenePresenter` (S4.1)
  is interim.
- Standing rules this design obeys: one viewer for every game (3D only for 3D games); the Shared viewer is a clone of
  BMT's World tab and BMT switches only with no fidelity or performance loss (captures of the same views, frame time
  p50/p99, load time, memory, with the existing profilers); per-game shaders (each game its own shader set, never a
  family approximation); decompile-first parity; the capture is the live renderer; no partial classes in BMT (UI
  code-behind excepted); one decode path; no feature flags; legacy preview and capture paths are retained until
  production-path parity passes (ledger rule, `docs/design/bmt-shared-foundation-remainder-20261005.md:35-38`). Under the
  combination model the no-loss rule binds in both directions: neither BMT's World tab nor `NativeSceneView`'s
  consumers may lose fidelity, behavior or performance.
- Slices of the S3/S4 plan that change: S4.3 (`WorldViewport3D`) becomes the world-surface host over the merged
  renderer; S4.6 (default renderer chunk streaming and override hooks) is replaced by this program; S4.7 and S4.8 land
  on the merged frame body and diagnostics instead of wrapping the World tab.

Units incident, corrected: the first real world probe refused correctly declared classic game-unit scenes because of
the legacy-interpretation guard. A local diagnostic edit that composed the presentation document as
`SceneUnits.Unknown` was made and reverted within the hour; it never landed anywhere. The fix is the foundation's
`04edf8e0` ("Preserve source coordinates across native world presentation"), now on canonical main `bd4c32ae`, which
BMT pins in a landing now running. Facts that still matter:

- The guard is `Core/Models/SceneDocumentMetadataValidation.cs:24-35`: unless source coordinates are retained it throws
  `InvalidDataException` when `ModelDocument.Units.MetersPerUnit` is not exactly 1.0 or when `SourceBasis` is not
  "legacy" (all directions null with unknown handedness, or +Y up, +Z forward, right-handed). `SceneUnits.Unknown` is
  `new(1)`, so relabeling a document Unknown would pass the guard only by discarding its true units.
- Every classic world document declares non-1 units (Arena 1/64 m, Daggerfall 1/10,240 m, Battlespire 2^-14 m,
  Redguard 1/20,480 m, Shadowkey 1/512 m, all with Assumed provenance), and Arena's basis (-Z forward, -X right) and
  Shadowkey's zone basis (+Z up) would also fail the basis half of the guard.
- Both public `ScenePresentationWorkspace` constructors and `SceneValidation.ValidatePose` apply the guard; only
  `ScenePresentationWorkspace.CreateForPose` over an evaluator from `ScenePoseEvaluator.CreateInSourceCoordinates`
  (`SceneValidation.ValidatePoseInSourceCoordinates`) defers it. `04edf8e0` added `NativeSceneInput.CreateInSourceCoordinates`
  and made `NativeWorldScenePresenter` open its composed document that way (`NativeWorldScenePresenter.cs:238-241`),
  while `WorldSceneModelComposer.cs:82` passes the world document's declared `Units` with a null basis.
- `NativeScenePresenter` (the AWE, NMT and BMT Shadowkey preview path) still always builds the legacy
  `new NativeSceneInput(document, sceneIndex)` (`NativeScenePresenter.cs:573,579`), so a preview of a document with
  declared units still hits the guard. Section 3.2 makes declared units and basis a first-class input of the merged
  renderer on both surfaces.

## 1. Inventory of BMT's D3D12 renderer

### 1.1 Sizes (measured 2026-10-08)

| Area | Path (under `src/BethesdaMultitool/`) | Files | Lines |
|---|---|---|---|
| World and reference rendering | `Core/Formats/Nif/Rendering/D3D12/` (incl. `Viewer/`, `Animation/`) | 72 | 33,004 |
| GPU infrastructure and adapters | `Core/Formats/Nif/Rendering/Gpu/` (mostly `Gpu/D3D12/`) | 68 | 19,130 |
| HLSL | `Core/Formats/Nif/Rendering/Gpu/Shaders/**` (51 shaders + README) | 52 | 8,739 |
| World tab 3D control | `App/Controls/WorldView3D/` | 36 | 18,586 |
| World tab 2D control (context only) | `App/Controls/WorldMap/` | 44 | 13,622 |
| NIF scene viewer control | `App/Controls/BethesdaSceneViewer/` | 15 | 3,165 |
| Other rendering subsystems the renderer uses | `Core/Formats/Nif/Rendering/{Atmosphere 3,705; Water 3,477; Terrain 1,891; Lighting 1,893; Vegetation 1,301; Particles 3,536; Materials 1,306; Scene 1,276; Inspection 2,349; Walk 1,892; Camera 2,199; Animation 10,408; Skinning 2,248; Textures 4,355; Geometry 3,733; Viewer 3,833; Profiling 1,046; Abstractions 323}` | | about 51,000 |

For comparison, Shared's current native scene stack: `src/Slfx77.Multitool.WinUI.Direct3D12/` 21,848 lines (95 files
in `Scenes/`, 3 in `Worlds/`, 14 at the root), plus the WinUI-free `src/Slfx77.Multitool.WinUI.Direct3D12.Shaders/`
(net10.0, 26 files, 3,180 lines: `ShaderCompiler`, `IShaderSourceProvider`, `ShaderPipelineCache`, `ShaderPassPlan`,
`ShaderBytecodePack`, `ShaderDescriptorHeap`, `NativeFrameRecorder`, `NativeBufferBlocks`, `NativeFenceWaiter`).

Largest renderer files: `ReferenceRenderer12.cs` 7,760 (plus the partial `ReferenceRenderer12.FnvDiagnostics.cs` 174),
`WaterRenderer12.cs` 3,812, `WorldView3DControl.SceneCapture.cs` 3,083, `ReferenceMeshCache12.cs` 2,508,
`WorldView3DControl.Frame.cs` 2,423, `TerrainRenderer12.cs` 1,741, `WorldView3DControl.Atmosphere.cs` 1,613,
`ReferencePipelineFactory12.cs` 1,528, `GpuTextureCache12.cs` 1,505, `ReferenceDecodedMeshDiskCache12.cs` 1,454,
`BethesdaViewerRenderSession12.cs` 1,402, `GpuSpriteRenderer12.cs` 1,173, `GpuTonemapPass12.cs` 1,171,
`GpuSwapChainSurface12.cs` 1,057, `BethesdaViewerStaticRenderer12.cs` 1,017, `GpuDevice12.cs` 994,
`FrameProfileAccumulator.cs` 939, `GpuTonemapSettings.cs` 911.

### 1.2 Components and responsibilities

Classification: **G** generic as is (moves unchanged apart from namespace), **GP** generic after parameterization (the
parameter is named), **B** Bethesda-specific (stays in BMT as a plug-in). Classifications marked (inferred) come from
names, sizes and the parity matrix rather than a full read.

Device and frame infrastructure (`Gpu/D3D12/`):

| Component | Lines | Responsibility | Class |
|---|---|---|---|
| `GpuDevice12` | 994 | Device creation (`PreferHardwareThenWarp`), queues, frames in flight (2), ring per slot RAM-scaled 16..512 MB, shader-visible heap of 131,072 descriptors with 49,152 persistent, deletion queue of 2 frames (parity N2) | GP: budgets and adapter policy become options |
| `GpuAdapterPolicy` | 26 | Hardware, then WARP | GP (see decision Q3) |
| `GpuDescriptorHeapAllocator12`, `GpuRingBuffer12`, `StagingRingAllocator`, `GpuUploadQueue12`, `GpuDeletionQueue12`, `GpuCommandRecorder12`, `D3D12FenceWaiter`, `GpuFixedFootprintTracker12`, `GpuMeshResidencyPins12`, `*Retirement12` | 375, 296, 150, 255, 168, 222, 74, 122, 51, about 200 | Descriptor, ring, upload, deletion and recording machinery; already partly on Shared `NativeFrameRecorder`, `NativeBufferBlocks`, `ShaderDescriptorHeap` | G (inferred) |
| `GpuGeometryArena12`, `GpuGeometryStagingRing12`, `GpuMeshBufferFactory12`, `GpuMeshResources12`, `GpuMeshUploader` | 713, 249, 166, 171, 149 | Geometry sub-allocation and staging | G (inferred) |
| `GpuTerrainArena12`, `GpuTerrainStagingRing12`, `GpuTerrainCellCache12`, `GpuTerrainCell*` | 350, 331, 242, about 180 | Chunk residency; on Shared `NativeBufferBlocks` since the foundation's terrain ownership work (`docs/native-terrain-ownership.md`, `1e4e745c`) | GP: chunk payload layout |
| `GpuTextureCache12`, `GpuTexturePayload`, `DdsGpuTexturePayloadParser`, `GpuTextureFormatHelpers12`, `GpuSolidTextureFactory12`, `ReferenceDecodedTextureDiskCache12` | 1,505, 97, 211, 86, 274, 162 | Texture residency, DDS/BC upload, solid fallbacks, disk cache | GP: texture source; DDX decode stays in BMT (DDXConv is Kran's MIT code, never relicensed) |
| `NifGpuTextureResolver` | 627 | NIF texture path resolution | B |
| `GpuShaderCompiler12`, `EmbeddedShaderSourceProvider`, `GpuShaderBytecodePack12`, `ShaderPermutations` | 294, 21, 143, 469 | The only compiler (unbounded-descriptor flag unconditional, bytecode cache keyed by file, entry, profile and sorted macros), flat embedded-name lookup through Shared `IShaderSourceProvider`, DXBC sidecar via Shared `ShaderBytecodePack`, the permutation inventory that tests iterate | G (compiler, pack); B (the permutation inventory and HLSL) |
| `GpuRootSignature12` | 520 | The renderer's root signature | GP: root layout becomes the shader-set ABI (section 2.5) |
| `GpuSwapChainSurface12` | 1,057 | World tab's own swap chain on a raw `SwapChainPanel`, `Present(1)` | Retired: replaced by Shared `NativeViewport` surfaces (parity N1, N6) |
| `GpuOffscreenSceneTarget12`, `Direct3D12`-style readback | 635 | Offscreen HDR target for captures, top-down and export | G |
| `GpuTonemapPass12`, `GpuTonemapSettings`, `TonemapHistoryKeyBuilder`, `ClassicHdrPassPlan`, `WeatherImageSpaceEvaluator`, `SkyrimImageSpaceReference`, `ModernImageSpaceReference` | 1,171, 911, 23, 319, 689, 77, 36 | HDR float target, 4x MSAA default, reversed-Z D32, tonemap into the 8-bit back buffer (parity N11), per-game image space | GP: the pass mechanism; B: the image-space evaluators and tonemap shaders |
| `GpuTimestampProfiler12`, `GpuVideoMemoryBudgetWatcher`, `GpuVideoMemoryMonitor12`, `GpuReferencePipelineStatistics12` | 348, 164, 191, 256 | GPU timing and budget telemetry | G |
| `GpuSpriteRenderer12` | 1,173 | Headless CLI sprite renderer (SKIN2000.pso replica) | B (uses the shared device) |
| `ReferenceDecodedMeshDiskCache12`, `ReferenceDiskCachePaths` | 1,454, 63 | Decoded-mesh disk cache | GP: cache key and payload version come from the mesh source |

World rendering (`D3D12/`):

| Component | Lines | Responsibility | Class |
|---|---|---|---|
| `ReferenceRenderer12` (+ FnvDiagnostics partial) | 7,934 | Placed objects: cull (cache plus `NonPumpingParallel` partitions), time-sliced batch build (2 ms), upload pacing (2 ms), instancing, opt-in indirect and static-packet submission, blended draws, shadow and mirror passes, particles, CPU skinning, grass routes, SpeedTree wind and LOD, FormID heatmap, FNV diagnostics. Line map in section 1.2.1 | Split: G (about 40 percent, inferred: cull, batch build and publication, instance submission, blended sort, shadow replay) and B (per-game material paths, about 112 FNV/FO4/Oblivion/Starfield identifiers) |
| `ReferenceMeshCache12`, `ReferenceMeshDecoder12`, `ReferenceSubmeshDecoder12`, `ReferenceDecodedMesh12`, `CachedNifMesh12`, `CachedSubmesh12`, `CachedCellMesh12`, `BatchMeshSnapshot`, `MeshMaterialization*` | 2,508, 784, 182, 195, 173, 597, 102, 36, 51 | Mesh cache keyed `ModelPath#VariantKey`, LRU of 2,048 meshes, collision cache 128 MiB (parity Q4), decode of NIF into the renderer's CPU layout | GP: the cache and CPU layout are generic; the decoder is B (NIF) |
| `ReferencePipelineFactory12`, `ReferencePipelineRecipe12`, `ReferencePipelineRenderState12`, `ReferencePipelineConstructionTransaction12`, `ReferenceShaderRoute12`, `ReferenceBlendPipelineKey`, `ModernStandardOpaqueShaderPolicy` | 1,528, 113, 20, 96, 144, 10, 209 | Material to PSO: shader route, blend, depth, cull, alpha test, per-game routes (`GrassShaderProfile.ForGame`, Starfield and modern standard macros) | GP: recipe and PSO cache are generic; routes are B |
| `OpaqueBatchRegistry12`, `OpaqueSubmissionPacket12`, `StaticOpaquePacketPolicy`, `OpaqueIndirectSubmissionPolicy`, `OpaqueFrontToBackPolicy`, `OpaqueSubmissionOrderPolicy`, `BlendedReferenceDraw`, `ITransparencyInterleave`, `ReferenceBatchSet` | 509, 549, 289, 105, 125, 109, 35, 18, 53 | Instancing, indirect submission, sort orders, transparency interleave with water | G (inferred) |
| `ShadowMapRenderer12`, `ShadowCascadeSubmissionPolicy`, `ShadowComparisonPcf12`, `Fo4SplineShadowDiagnosticPolicy` | 348, 81, 187, 27 | Four cascades, PCF | G, except the FO4 diagnostic (B) |
| `TerrainRenderer12`, `TerrainCellCpuBuilder`, `TerrainTextureResolver12`, `TerrainPipelineFactory12`, `BuiltCellCpuData` | 1,741, 189, 253, 262, 36 | LAND terrain: 3 ms per frame, builders cores/4 clamped 4..8, cache 1,024 + 256, retain radius 10 (parity Q3) | GP: streaming scheduler and arena; B: LAND vertex and layer format, LTEX resolution |
| `WaterRenderer12`, `WaterPipelineFactory12`, `WaterPipelineSet12`, `ModernWater*`, `OblivionWater*`, `WaterPersistentSlotReturn12` | 3,812, 382, 69, 213, 984, 12 | Per-game water (`WaterProfile.PixelShaderFile` plus the FO76 float-optics gate), planar reflection, noise and simulation compute, Oblivion displacement | B (a feature plug-in); the planar reflection pass mechanism is GP |
| `SkyGeometryRenderer12`, `SkyBillboardRenderer12`, `SkyPipelineFactory12`, `SkyRenderPassPolicy12` | 598, 252, 192, 31 | Sky dome and celestial billboards (Shared already adapted the sky pass into `ScenePipelineResources` and `SceneSkyProjection`, per `WinUI.Direct3D12/NOTICE.md`) | GP: the pass; B: climate and weather layers |
| `CellGridDebugRenderer12`, `CollisionDebugRenderer12`, `NavMeshRenderer12`, `SelectionHighlightRenderer12`, `ExportFramingOverlay`, `AnalyticOverlayLineMetrics`, `GeometryDrawValidator12`, `MeshPackingValidator12` | 459, 387, 478, 216, 190, 28, 215, 69 | Debug overlays, selection box (already adapted into Shared's `SceneSelectionOverlay`), validators | G, except navmesh (B data, G drawing) |
| `LiveParticleOwner12`, `Animation/CpuMeshSkinner12`, `WorldActorMeshDecoder12` | 213, 360, 32 | NIF particles, CPU skinning of actors | B |
| `Viewer/BethesdaViewerRenderSession12`, `BethesdaViewerStaticRenderer12`, `BethesdaViewerSceneDecoder12`, `BethesdaViewerScenePoseMaterializer12`, `BethesdaViewerAnimatedPose12`, eye, skin and alpha-to-coverage bindings | 1,402, 1,017, 356, 679, 535, about 230 | The NIF scene viewer (Explore Assets, NIF converter, single-file preview) on Shared `NativeViewport` through `BethesdaNativeViewportRenderer`, with its own 64 MB / 16,384-descriptor context (`BethesdaSceneViewerGraphicsContext12`, parity N2) | Moves onto the shared renderer as the Bethesda preview plug-in (slice R8) |

#### 1.2.1 Reference renderer, mesh cache and pipelines in detail

- Construction: `ReferenceRenderer12(GpuDevice12, GpuCommandRecorder12, GpuRingBuffer12, GpuRootSignature12,
  GpuDescriptorHeapAllocator12, ReferenceMeshCache12, GpuDeletionQueue12, BethesdaGame, ReferenceEnabledOverrideStore?)`
  (`ReferenceRenderer12.cs:969`). There is no `SetGame`: the only caller (`WorldView3DControl.Pipeline.cs:199`) rebuilds
  the renderer on every ESM switch. Every world renderer takes the same backbone (device, recorder, ring, root
  signature, descriptor heap, deletion queue), which is the natural `RenderDevice` boundary.
- Line map of `ReferenceRenderer12.cs`: 1-570 fields, shadow, mirror, wind and toggle state; 570-950 cull scratch,
  bounds queries, FormID heatmap; 950-1300 constructor, setters, `LoadData`; 1300-1530 per-game texture state and FNV
  eligibility; 1626-2008 cull-cache and batch-reuse policy types; 2066-2762 `Render` setup, frustum and cull;
  2763-3072 time-sliced batch build, publication, particles, skinning, stats; 3073-4127 batch build
  (`ProcessMainBatchReference` 3399, `ResolveOpaquePipeline` 3756, publish 3913); 4128-4549 blended, shadow and mirror
  passes; 4732-5168 instance constants and the static opaque packet; 5168-6330 `DrawOpaqueBatches` and the indirect
  flush; 6331-6895 blended draws; 6895-7760 particles, wind, sway, cascade sort, exact cull, grass distance, SpeedTree
  LOD. Picking is not in the renderer: the World tab picks in `Input.cs` and `Camera.cs` using
  `TryGetMeshLocalRadius` and `TryGetMeshLocalBounds` (`ReferenceRenderer12.cs:687,692`).
- Mesh cache (`ReferenceMeshCache12.cs:173`): key `MeshArchiveSet.GetCacheIdentity(NormalizeModelPath(path))` plus
  `"#" + AlternateTextureSet.VariantKey` (lines 833-843); entry LRU auto-sized `Clamp(unique + 512, 2048, 49152)`;
  GPU residency through Shared `Core.Lifetime.ResourceResidencyCache` with a 4 GiB geometry budget and
  `2 x 49,152 + 4,096` entries; decoded CPU LRU 256 MB by default (adaptive 4..8,192 MB from the World tab); collision
  LRU 128 MB; uploads at most 4 MB per frame (1..64) under the 2 ms budget with an EMA cost per byte; decode jobs on
  `Task.Run` from a nearest-first `PrioritizedKeyQueue` with `CpuBudget` concurrency (1..16); disk writes through a
  bounded channel of 64 to one writer; GPU realization (`UploadDecodedMesh`, lines 1727-2298) on the render thread only.
- Disk cache (`ReferenceDecodedMeshDiskCache12`): magic `FNVMC12\0`, `.fdmc`, decoder version 100, under
  `%TEMP%\BethesdaMultitool\ReferenceDecodedMeshCache12\v100`, 4 GB soft cap pruned to 80 percent; the container is
  generic, the payload is Bethesda's.
- CPU vertex (`Gpu/GpuMeshUploader.GpuVertex`): 60 bytes (position f3, normal f3, uv f2, RGBA8, tangent f3,
  bitangent f3) with 16-bit indices. Shared's scene vertex is 152 bytes (position, normal, float4 color, eleven UV
  sets, tangent, binormal) with 32-bit indices. The core therefore carries versioned vertex layouts and both index
  widths; neither consumer's format is forced on the other.
- Geometry arena (`GpuGeometryArena12`, 713 lines) already sits on Shared `ByteArenaAllocator` and `NativeBufferBlocks`:
  16 MB blocks, dedicated blocks for large meshes, 16-byte alignment, 4 GiB ceiling, upload-heap backing by default.
- Texture cache (`GpuTextureCache12`): refcounted bindless entries released at refcount zero (no byte LRU), a
  placeholder on a cold miss, resolution on a bounded queue and upload on a dedicated worker through a copy queue
  (`GpuUploadQueue12`), at most 16 uploads and 48 MB per frame.
- Pipelines (`ReferencePipelineFactory12(GpuDevice12, GpuRootSignature12, BethesdaGame)`): a fixed family of 26 PSOs
  (direct and instanced, back and double sided, decal, no-depth, alpha-to-coverage when MSAA, mirror twins with
  flipped winding, shadow), Oblivion classic-skin and eye PSOs, grass routes from `GrassShaderProfile`, and blend PSOs
  in per-route Shared `ShaderPipelineCache<ReferenceBlendPipelineKey>`. `ReferencePipelineRecipe12` fixes reversed-Z
  `GreaterEqual`, D32, the scene color format and decal bias 64 / slope 1.
- Root signature (`GpuRootSignature12.cs:462-518`, version 1.1, built through Shared `ShaderPipelineResources`): slot 0
  b0 per frame, 1 b1 per draw, 2 b2 per mode, 3 table t0-t7, 4 unbounded Texture2D space1, 5 root SRV t8 instance
  matrices, 6 b3 atmosphere, 7 t9 point lights, 8 u0 water UAV table, 9 unbounded TextureCube space2, 10 unbounded
  Texture2DMS depth space3, 11 four root constants b4 (terrain grid), 12 t10 light tiles; static samplers s0-s8
  (anisotropic wrap and clamp variants, linear clamp, point clamp, comparison, Oblivion water). Slots 8 and 11 are named
  after Bethesda subsystems; everything else is generic.
- Submission: one ring block per frame holds every batch's world matrices (stride 64) at t8, each batch a 256-byte
  `InstanceDrawConstants` at b1, then `DrawIndexedInstanced`; blended draws sorted back to front on clip-space w with
  registration order as the tie break; water interleaved through `ITransparencyInterleave.DrainDownTo`; shadows by a
  counting sort per cascade.
- Defaults carried by environment variables today: indirect submission, static opaque packets (FO76 and Starfield
  only), front-to-back opaque order and the small-prop distance LOD (radius 96, 0.6x) are OFF unless an environment
  variable opts in; unified transparency, engine z-write, batch reuse and parallel cull are ON; `FALLOUT_VIEWER_HDR=0`
  forces an 8-bit scene; `FALLOUT_VIEWER_SHADOW_RES` overrides the shadow map size. See decision Q13.
- Threading: everything on the UI (STA) render thread guarded by `_ownerThreadId`, except the cull, which uses
  `NonPumpingParallel.For` because `Parallel.For` waits pump COM and crash with 0xc000027b (`ReferenceRenderer12.cs:2678`).

### 1.3 Dependencies on BMT-only types

Read directly or reported by the inventory passes; the complete per-file list is an R0 item.

- NIF model and material semantics: NIF readers and `RenderableSubmesh`/`NifRenderableModel`, shader property flags
  and alpha property bits (Oblivion grass authors `0x12ED`), `NifD3D12BlendMapper`, `StarfieldMaterialNormalPolicy`,
  NIF billboard nodes, particles, skinning, FaceGen and NPC assembly (`Rendering/Npc` 12,343 lines).
- The game axis: `BethesdaGame` (the only game axis; per-game shader tokens `morrowind`, `oblivion`, `fo3`, `fnv`,
  `skyrim`, `fo4`, `fo76`, `starfield`), `GameProfile` (for example `AmbientLightScale` through `uAmbientColor.w`),
  `EngineFamily.Tes4` meaning "Oblivion and later".
- ESM world data through `Core/WorldData/WorldViewData` (21 App files use it): placed references (position, rotation,
  scale, base FormID, MODS/MSWP/MODC variants, OBND, XESP, initially disabled), cells and worldspaces, LAND
  (heights, VCLR, ATXT/VTXT), LTEX, WATR, CLMT/WTHR/regions, IMGS/IMAD, GMST moons, LIGH, navmeshes, SpeedTree.
- Core files outside the renderer directories that reference it: `Core/WorldData/CaptureSceneCensus.cs`,
  `WorldRenderCache.cs`, `WorldRenderStats.cs`, `Rendering/Abstractions/IReferenceRenderer.cs`,
  `Rendering/Scene/RenderableReference.cs`, `ReferenceVisibilityKey.cs`, `Vegetation/GrassShaderProfile.cs`,
  `GrassScatterProfile.cs`, `Atmosphere/SunShadowMath.cs`.
- Headless CLI users of the device (net10.0, no WinUI): `CLI/Rendering/Nif/RenderNifProcessor.cs`,
  `CLI/Rendering/Npc/NpcRenderPipeline.cs`, `CLI/Rendering/SpriteRenderBackendSelection.cs`,
  `SpriteRenderBackendSelector.cs`. This is why the generic core must be a portable net10.0 assembly (section 2.2).
- Shared types BMT's renderer already uses: 22 BMT files import `Slfx77.Multitool.WinUI.Direct3D12.Shaders`
  (`NativeFrameRecorder`, `NativeBufferBlocks`, `ShaderBytecodePack`, `ShaderPipelineCache`, `ShaderCompiler`,
  `ShaderDescriptorHeap`, `IShaderSourceProvider`). The move continues an extraction already under way: Shared's device,
  queue, fence and swap-chain code was adapted from BMT's `GpuDevice12`, `D3D12FenceWaiter`, `GpuCommandRecorder12`
  and `GpuSwapChainSurface12`, its sky pass from `SkyGeometryRenderer12`, its selection outline from
  `SelectionHighlightRenderer12` and its normal-map basis from `reference.frag.hlsl` (`WinUI.Direct3D12/NOTICE.md`).

### 1.4 Threading

From the parity matrix and the files read (exact worker topology is an R0 item):

- The World tab renders on the UI thread from `CompositionTarget.Rendering` with `Present(1)` (vsync), every tick while
  visible; it skips when collapsed, without a surface or without data (N6, N7).
- It waits for the frame slot BEFORE sampling the camera, then filters the time step (median of three, then a 0.1 s
  clamp, `Camera/FrameDeltaFilter.cs`) (N8, N9). Shared already ported this as `Core/Presentation/FrameDeltaFilter`
  and frame-driven `ViewportCameraInput` (S4.2, integrated `4fc018a7`).
- Mesh and terrain decode run on worker threads (terrain builders cores/4 clamped 4..8); GPU uploads are admitted on
  the render thread within per-frame budgets (terrain 3 ms, references 2 ms and 4 MiB, batch build 2 ms) (Q3, Q4).
- Ground raycast performs two cold warm-ups per frame (R6). Captures, top-down rasters and projection export detach the
  live loop while they run (T2, T3, T5).
- A frame failure aborts and retries; the loop detaches after three consecutive failures (N10). Shared's host stops on
  the first failure (`NativeViewport`); this difference must be resolved (decision Q3b).

### 1.5 Resource budgets that must survive the move

| Budget | BMT World tab | Source |
|---|---|---|
| Frames in flight | 2 (`NativeFrameRecorder.FramesInFlight`, Shared) | `WorldView3DControl.Device.cs` |
| Upload ring per slot | 256 MB at 24 GB RAM or more, 128 MB at 12 GB or more, else 64 MB; environment clamp 16..512 MB | `Device.cs:111-119` |
| Shader-visible descriptors | one heap of 131,072 (49,152 persistent, the rest a per-frame bump region) | `Device.cs:134-141` |
| Deletion latency | frames in flight | `GpuDeletionQueue12` |
| Color, depth | scene `R16G16B16A16_Float`, 4x MSAA when probed, reversed-Z `D32_Float` (clear 0, `GreaterEqual`), tonemap to an 8-bit back buffer | `GpuSceneFormats.cs:37`, `GpuDevice12.cs:935` |
| Shadows | 4 cascades, radii 2,048 / 8,192 / 32,768 / 131,072, map 1,024, 2,048 or 4,096 by VRAM (environment 512..8,192) | `ShadowMapRenderer12.cs:41,300-330` |
| Placed lights | 64 per frame, 64 per interior cell, 16 per exterior cell, 16-pixel light tiles | `PlacedLightFrameBudget` |
| Terrain | 3 ms/frame, builders through `CpuBudget` (environment 1..16), cache 1,024 + 256 cells, plan radius 10, VRAM share 0.35 | `TerrainRenderer12.cs:58-100` |
| References | 2 ms upload and 2 ms batch build per frame, 4 MB uploads per frame, mesh LRU 2,048..49,152, geometry residency 4 GiB, decoded CPU LRU 256 MB default, collision 128 MB | section 1.2.1 |
| Textures | 16 uploads and 48 MB per frame, refcounted residency | `GpuTextureCache12` |
| Draw distance | 16 cells default, 4 minimum, 800,000 units maximum, step x1.25 | Q1 |
| Near / far | near 16 x unit scale; far 2 x draw distance + abs(Z) + 2 cells; ortho sky far 32,000 | O9 |
| Camera-relative origin | snapped to a 4,096 grid | O10 |
| Export / capture | tile max 2,048, image max 16,384, 2x supersample when not MSAA | T2, T3 |
| Scene viewer (NIF previews) | 64 MB ring, 16,384 descriptors | N2 |
| Shared `NativeSceneLimits` defaults today | inspection 8 MiB, presented normals 512 MiB, transmission 256 MiB, MSAA color 320 MiB; geometry, texture and depth caller-supplied (NMT thumbnails pass 256 MiB / 512 MiB / 32 MiB, BMT Shadowkey capture 256 / 512 / 128 MiB) | `NativeSceneLimits.cs:33-36` |

### 1.6 What the World tab's 3D control does around the renderer

`App/Controls/WorldView3D/` (36 files, 18,586 lines), by partial, mapped to the parity matrix rows (N to V):

| Partial | Lines | Responsibility | Goes to |
|---|---|---|---|
| `Frame` | 2,423 | The frame body: slot wait, camera advance, streaming, uploads, passes (sky, terrain, references, shadows, water, overlays, tonemap), HUD stats | Core `WorldRenderer.RenderFrame` (G) plus Bethesda features (B) |
| `Device`, `Lifecycle`, `Pipeline` | 283, 555, 293 | Own `GpuDevice12`, surface on raw `SwapChainPanel`, resize, device-removed recreate, pipeline error latching | Shared device and `NativeViewport` (N1 to N5, N12) |
| `Cells` | 709 | Cell set and draw-distance square (`VisibilityCylinder`, `QueryCellsInRadius`), cell and worldspace browsers | Core streaming scheduler (G) over the ESM chunk source (B) |
| `Atmosphere`, `PointLights`, `WaterDisplacement` | 1,613, 419, 53 | Climate, weather, regions, image space, IMAD, sun, moons, wind, shadows, placed light caps | Bethesda environment and feature plug-ins (B) |
| `Camera`, `Input`, `Projection` | 504, 664, 344 | Fly/walk, framing, teleport, key commands, picking with cycling and history, projections | Shared `ViewportCameraInput` (done), projection presets (S4.4), picking orchestration (S4.5); key commands B |
| `GroundRaycast` | 496 | Walk ground ring, ceiling ray, capsule sweep over Havok and OBND data | Core walk collision over plug-in collision data (GP) |
| `Hud`, `Toolbar` | 300, 869 | HUD (fps median, p99, 1% low, cells, refs, submissions, camera), status overlay, settings funnels | Shared HUD shell (S4.3) plus Bethesda HUD lines (B) |
| `SceneCapture`, `ShadowCapture`, `Export3D`, `ExportButton`, `ExportPanel`, `TopDown` | 3,083, 138, 369, 335, 463, 509 | Profiler captures, shadow telemetry, projection export, the 2D top-down raster provider | Core capture and offscreen work over the same `WorldRenderer` (G); export UI S4.7 |
| `Profiling`, `ProfilerFixtures`, `ProfilerPostProcess`, `FrameProfileAccumulator`, `WorldViewCaptureTelemetry` | 726, 147, 176, 939, 339 | About 50 `Profiler_*` members, stage timing, aggregates, histograms | Core diagnostics (G, S4.8) plus Bethesda diagnostics (B) |
| `Assets`, `ActivatorState` | 139, 79 | Asset watch rebuild, rename resolution, activator visibility preview | B |

The frame body, `RenderFrameD3D12` (`Frame.cs:1047`), entered from `OnRendering` (`Frame.cs:336`, attached at 322):
gates (collapsed, no surface, no data); `WaitForFrameSlot` (372); time step, per-frame tonemap adaptation (388-391),
`FrameDeltaFilter.Push` (398); `FlythroughCameraController.Update` (402); then `BeginFrame`, deletion-queue tick,
video-memory tick, ring and heap frame reset (1055-1070); clear and bind (1077-1104); far plane `2R + |z| + 2 cells`,
origin snapped to the 4,096 grid, `viewProjScene`, `viewProjAbsolute`, `viewProjSky`, `VisibilityCylinder`
(1157-1176); wind (1185-1233); shadow and water ring reservations (1240-1280); `BindAtmosphereConstants` (1294); sky
(1313); water reflection planning, either the Oblivion scene mirror or a sky-only planar reflection (1334-1406);
terrain (1419); opaque references with blended draws deferred (1479-1497); NIF water planes (1514); scene mirror
(1525-1595); reflection bind (1598); water and transparency, either the unified stream (1629-1786) or the legacy split
(1787-1981); cell grid (1989); sun shadow cascades as the last HDR pass, sampled next frame (2009); tonemap resolve
(2022); LDR overlays: navmesh, collision, export framing, selection (2034-2087); HUD text (2098); `EndFrame` (2106) and
`Present` (2113). Uploads have no stage of their own; each renderer uploads inside its `Render`. Grass and particles
are inside `ReferenceRenderer12`.

The control reads 58 distinct `WorldViewData` members (`Game` 65 references, `Worldspaces` 41, `RenderCache` 27; the
list is in the World tab inventory under R0). Disposal runs top-down (asset sources, loop, render resources, readback
drain, GPU idle, targets, reference pipeline, feature renderers, then the backbone in reverse creation order); a tab
unload releases only the surface.

The 3D control's partial-class layout is not carried over: each partial becomes a collaborator class when it moves (the
no-partial rule), which is how R1 below splits it.

### 1.7 BMT's three render paths today, one after this program

1. The World tab: its own `GpuDevice12` (`WorldView3DControl.Device.cs:88`) and swap chain, `ReferenceRenderer12`
   (which creates its own `ReferencePipelineFactory12`, `ReferenceRenderer12.cs:988`) and the feature renderers.
2. The scene viewer (`BethesdaSceneViewerControl`, hosted by `AssetBrowserTab.xaml.cs:665-669`,
   `NifConverterTab.xaml.cs:53`, `SingleFileTab.xaml.cs:210`): Shared `NativeViewport` plus
   `BethesdaNativeViewportRenderer` driving `BethesdaViewerRenderSession12`, which renders a `BethesdaViewerScene` (not
   a ModelDocument) with its own `GpuTextureCache12`, an upload-heap `GpuGeometryArena12`,
   `ReferenceMeshCache12.UploadDecodedMesh`, per-game pipelines from `GetOrCreateReferencePipelines(game)`, sky and water
   renderers and `BethesdaViewerStaticRenderer12` (non-instanced b1 path), on a second `GpuDevice12` shared app-wide
   (`BethesdaSceneViewerGraphicsContext12.Create`, 131,072 descriptors with 16,384 persistent, 64 MiB ring per frame).
   Classic previews in Explore Assets still come from the legacy assemblers: `ClassicLevelPreviewSource`
   (`Core/AssetBrowse/ClassicLevelPreviewSource.cs:157-245`) and `ClassicMeshPreviewSource` run
   `RedguardSceneAssembler`, `ArenaLevelPreview`, `DaggerfallRdbSceneAssembler`, `DaggerfallBlockSceneAssembler`,
   `Bs6SceneAssembler`, then `XnGineViewerSceneAdapter` and `BethesdaViewerSceneGlbAdapter.FromGlbScene`.
3. Shared's renderer on the window's `Direct3D12Graphics` device: `NativeScenePreview` and `NativeScenePresenter` for
   the Shadowkey preview (`AssetBrowserTab.Shadowkey.cs:44`; `ShadowkeyNativePresentation.cs` still uses the legacy
   `new ScenePoseEvaluator` and `ScenePresentationWorkspace`, accepted only because `ShadowkeyNeutralSceneAdapter`
   declares no units or basis), `NativeSceneCapture` with the legacy `NativeSceneInput` for `ShadowkeyNativeCapture.cs:179`,
   and `NativeWorldScenePresenter` for every classic 3D world in Explore Maps (`ClassicWorldMapPane.cs:199-201`).

So one BMT process holds three native device owners today. After the program one device per window draws all of it
through one renderer: the moved core, with the Bethesda plug-in for 1 and 2 and the per-game classic plug-ins for 3,
and the classic asset previews move from the assembler and GLB bridge to the ModelDocument scene readers (R8).

## 2. The merged renderer: principles, capability merge, object model and boundary (v2)

### 2.1 Principles (v2)

1. One renderer, two first-class API surfaces. The scene surface (`NativeSceneView`'s API) and the world surface (BMT's
   renderer API) are both public contracts implemented by the same renderer object. Neither wraps the other, and
   anything one surface expresses, the other can reach (last column of section 2.2).
2. The better mechanism wins, capability by capability, by evidence: probe coverage, gate results and measured
   performance. Where both sides share an origin (Shared's device, sky pass and selection outline were adapted from
   BMT), the variant with the better tests and the more general contract wins.
3. Move, do not rewrite. BMT's mechanisms are reshaped in place first (R1, proven byte-identical) and then moved;
   Shared's mechanisms move from `Slfx77.Multitool.WinUI.Direct3D12` into the portable core with their tests.
4. Interfaces sit at feature and frame granularity, never per draw. Hot loops (batch build, submission packets,
   culling) stay sealed, struct-based and non-virtual.
5. The consumer supplies shaders as shader sets. Shared ships the ABI per set and the `neutral` set (today's
   `Scene.hlsl`); BMT ships the Bethesda sets and one set per classic game.
6. One device per window, with per-view limits inside its pools (Q2).
7. Declared units and basis are inputs, through the foundation's source-coordinate path (section 3.2).
8. The capture is the live renderer: live frames, captures, thumbnails, top-down rasters and export tiles run one frame
   body.
9. No loss in either direction: gate A (BMT's World tab) and gate B (`NativeSceneView`'s consumers) both apply to the
   merged implementation, at every slice that changes a mechanism either side runs on (section 5).

### 2.2 Capability by capability (v2: new)

"Scene side" is Shared's current `NativeSceneView` stack (`src/Slfx77.Multitool.WinUI.Direct3D12/Scenes/**` over Shared
Core); "world side" is BMT's World tab renderer and its scene viewer. The last column says how the surface that lacked
the capability reaches it on the merged renderer.

| # | Capability | Scene side today | World side today | Merged renderer uses | Why | Reach from the other surface |
|---|---|---|---|---|---|---|
| C1 | Device creation | Internal `Direct3D12Device`, created lazily per window by `Direct3D12Graphics`; hardware only, no recovery, thread-affine | `GpuDevice12`: feature-level probe 12_2 to 12_0, DRED, MSAA probe, `GpuAdapterPolicy` (HardwareOnly, PreferHardwareThenWarp, WarpOnly) | BMT's creation code (probing, DRED, MSAA probe) inside Shared's ownership model (C2); the adapter policy an explicit option (Q3) | DRED and probing are diagnostics the scene side lacks; ownership is the scene side's strength | Scene surface: `Direct3D12Graphics` takes the option. World surface: `RenderDevice` options |
| C2 | Device ownership, leases, retirement | Counted `Direct3D12GraphicsLease`; graphics retire only after every host; `EstablishRetirement` (Uncertain, Drained, DeviceTerminal); failed cleanup retained and retryable; `RetireAfterFrame`, `Enlist` | Control-owned device torn down in a fixed order; `GpuDeletionQueue12` releases after the frame fence | Shared's ownership and retirement contract, implemented with BMT's fence-delayed deletion queue inside it | Shared's is proven by the 12-check lifecycle and 7-check device-removal probes and never releases on uncertain completion; BMT's queue is the cheap per-frame path | World surface: `RenderDevice` is acquired through a lease, so the World tab gains uncertain-retirement safety |
| C3 | Frame scheduling | `NativeViewport` runs `CompositionTarget.Rendering` only while ready, active, surfaced and invalidated or continuous; `SetPresentationActive` detaches | Always on while visible; frame slot wait before the camera sample; median-of-3 then 0.1 s clamp | `NativeViewport` scheduling; a world presentation reports `RequiresContinuousFrames` while visible; slot wait and `FrameDeltaFilter` through frame-driven `ViewportCameraInput` (S4.2, already a merge) | Idle previews stop drawing; worlds keep BMT's latency | Same host for both |
| C4 | Fault states | `NativeSceneViewState` (Empty, Preparing, Prepared, Presented, Faulted, Disposed), `Failure`, `RetainedCleanupFailures`; first frame failure faults permanently | Abort the frame and retry; detach after 3 consecutive failures; DRED log | Shared's state machine and cleanup reporting, with BMT's bounded retry of transient frame failures before `Faulted` (Q3) | Observable, explicit states for every consumer; resilience for long world sessions | World surface exposes the same snapshot and states |
| C5 | Input ownership and replacement | `NativeSceneInput` with an `IAsyncDisposable` source owner (claim and release); two-phase `ReplaceAsync` (prepare, commit, abort); request identity and staleness (`IsSourceCurrent`) | `LoadData(WorldViewData)` without a lease; asset-watch rebuilds; generations in `WorldViewerHost` | Shared's model for every input: a world presentation enters as a leased `WorldSceneInput` through the same two-phase replace | Prevents use after source retirement, which the world side handles ad hoc | World surface: `SetWorldAsync` with the same semantics |
| C6 | Budgets and admission | `NativeScenePreparationOptions`, `NativeSceneLimits` (refuse beyond the cap), `NativeSceneMaterialAdmission` (explicit reasons), `SceneValidation` | Adaptive sizing (RAM-scaled ring, VRAM-share terrain), LRU eviction, environment overrides, fail-soft `GameShaderPair` compile | Two levels: device pools sized by BMT's adaptive rules; per-view limits with Shared's semantics (a preview refuses beyond its cap, a streaming view evicts to its cap). Admission is explicit for every material route of every plug-in; a per-game compile failure is reported through the fault and diagnostic channel (Q7) | Exactness for previews and captures, scale for worlds, no silent degradation | Scene surface reaches eviction by declaring a streaming input; world surface reaches hard caps through limits |
| C7 | Coordinates, units, basis | Source-coordinate path (`04edf8e0`: `NativeSceneInput.CreateInSourceCoordinates`, `ScenePoseEvaluator.CreateInSourceCoordinates`, `ScenePresentationWorkspace.CreateForPose`) and the legacy guard for strict inputs | +Z up Bethesda units; camera-relative rendering with the origin snapped to a 4,096 grid | Shared's source-coordinate evaluation, plus `RenderSpace` (one declared rotation, unit-derived constants), plus BMT's camera-relative rendering with the snap size taken from the document's grid | Exact declared metadata and float precision far from the origin | Both |
| C8 | Pose evaluation and animation | CPU `ScenePoseEvaluator` and `ScenePresentationWorkspace`: skins, morphs, flipbooks, facing joints; `ScenePlaybackClock`, timelines, `NativeScenePlaybackSession` | NIF animation, `CpuMeshSkinner12` (actors, 30 Hz), KF binders, SpeedTree wind, particles | Each content kind keeps its evaluator (Shared for ModelDocument, the BMT plug-in for NIF); both feed one posed-geometry upload path through BMT's ring, replacing per-instance double-buffered upload-heap banks | One decode path per content kind; ring uploads are cheaper | Playback members work on any document; a world uses the world clock, and a document placed in a world keeps its clips |
| C9 | Geometry residency | Whole document resident; per-instance upload-heap vertex banks; shared index buffers; hard caps | Geometry arena (16 MB blocks), mesh LRU 2,048..49,152, residency cache (4 GiB), upload pacing (2 ms, 4 MB), decoded disk cache | BMT's | Scale and frame budget | A document's meshes are cache entries keyed by document identity and mesh; `NativeSceneLimits.GeometryBytes` charges them |
| C10 | Textures | Per-scene `SceneTextureResources` with `ScenePngAdmission`, PNG16, authored mips, retained-pixel budget, sRGB views | `GpuTextureCache12`: refcounted bindless entries, placeholder on miss, copy-queue uploads (16 and 48 MB per frame), DDS/BC, disk cache | BMT's cache and upload path; Shared's decoders (PNG, PNG16, authored mips) and BMT's (DDS/BC, DDX in the plug-in) as texture sources | Asynchronous uploads keep frames smooth; Shared's decoders are the validated ModelDocument path | Completeness rule in C11 |
| C11 | Presentation proof and completeness | `Presented` only after the current sample and viewport generation presented; `PresentedRevision`; capture refuses stale state | Streams with placeholders; capture waits for streaming quiescence and primes shadows | Live views draw placeholders while streaming and report `Prepared`; `Presented`, `CaptureFrame`, `NativeSceneCapture`, thumbnails and world captures require the requested set resident and quiescent (Shared's rule with BMT's settle and priming) | Exact captures and thumbnails, responsive live views | Both (Q15) |
| C12 | Descriptors | Heaps per resource owner, bound per owner | One shader-visible heap of 131,072 with persistent and per-frame regions; bindless | BMT's | Only one shader-visible CBV/SRV/UAV heap and one sampler heap per command list | Neutral-set tables become ranges of the device heaps |
| C13 | Shaders and pipelines | One embedded `Scene.hlsl`, compiled per adopted scene, up to 138 PSOs per renderer | `GpuShaderCompiler12` with bytecode cache and DXBC pack, `ShaderPermutations` inventory, per-game shader sets, keyed `ShaderPipelineCache` | BMT's shader-set model, compiled once per device and set, on Shared's compiler (already common), with a permutation inventory for every set including `neutral` | Per-scene recompilation is wasted time; the inventory keeps every shader under compile coverage | Scene surface picks a set through the input's plug-in (default `neutral`) |
| C14 | Draw submission | One draw per node and primitive; CPU frustum culling (`SceneClipVolume`); `SceneDrawOrder` (sky, opaque and mask, transmission, blend back to front, additive) | Instancing at t8, opt-in indirect and static packets, cull cache with `NonPumpingParallel` partitions, batch reuse, transparency interleaved with water | BMT's machinery; Shared's draw-order rules kept as the `neutral` set's pass order, pinned by the pipeline probes | Performance, and order exactness for previews | Both |
| C15 | Materials | `SceneMaterial` with explicit admission (Lambert, metallic-roughness, transmission, clearcoat, specular, IOR, emissive, occlusion, texture transforms, UV channels) | Per-game NIF routes (26-PSO family, classic skin and eye, grass) | Both, as plug-in translators into one `RenderMaterial` route model: a ModelDocument translator (neutral and classic sets) and the Bethesda NIF translator; explicit admission for both | Each content kind's semantics stay exact | A ModelDocument uses a game set's routes when its plug-in maps them (the classic games) |
| C16 | Color pipeline, MSAA, transmission | LDR sRGB BGRA8; 4x MSAA with a 1x fallback; `ResolveSubresource`; opaque snapshot with mips for transmission | HDR `R16G16B16A16_Float`, per-game tonemap and bloom, 4x MSAA probe, water opaque and depth snapshots | A frame graph per shader set: LDR for `neutral`, HDR for the Bethesda sets; one opaque-snapshot service shared by transmission and water | AWE and NMT pixels unchanged; Bethesda fidelity unchanged | A scene-surface consumer gets HDR by choosing a set that declares it (Q4) |
| C17 | Lighting and environment | One directional light plus ambient (`NativeSceneAppearance`) | Atmosphere constants (b3), 4 shadow cascades, tiled point lights (64 per frame), fog, image space | `IWorldEnvironmentSource`, with `NativeSceneAppearance` as the fixed environment | Both models are needed | A document can take a plug-in environment (for example a classic game's light ramp) in place of the appearance light |
| C18 | Sky | Document sky nodes with `SceneSkyProjection` (adapted from BMT) | `SkyGeometryRenderer12`, `SkyBillboardRenderer12` with climate and weather | One sky pass (no depth, own projection) fed by document sky nodes or the Bethesda sky feature | Same origin | Both |
| C19 | Billboards, flipbooks, facing joints | Typed `SceneBillboard` evaluated on the CPU; flipbooks as node visibility; facing-joint normals | NIF billboard nodes, leaf billboard basis, SpeedTree leaves | Each evaluator for its content; one billboard draw route | Exactness per content kind | Both |
| C20 | Picking and inspection | Raster inspection (ID targets `R32G32B32A32_UInt`, `SceneTriangleInspectionLimits`), triangle evidence, `InspectionSelection` cycling and history, inspection domains | CPU ray picking (candidate cells, terrain occlusion, collision mesh, OBB, sphere), cycling, 32-entry history | Both: ray picking for streamed worlds (element identities, no readback latency), raster inspection for exact pixel picks (posed, alpha aware); both yield `InspectionTarget`s in an `InspectionDomain` | Each is best at its case | `TryInspect` works on worlds; world hosts can request raster picks (Q16) |
| C21 | Selection outline | `SceneSelectionOverlay` (12 edges, depth independent, adapted from BMT) | `SelectionHighlightRenderer12` (OBND, mesh bounds, fallback cube) | One overlay renderer; posed-geometry bounds for documents, OBND or mesh bounds for world elements | Same origin | Both |
| C22 | Walk collision | `NativeSceneGeometryCollisionProvider` (visual triangles, `SceneWalkBody`, wall sliding; sky and billboards excluded) | Havok first, OBND fallback, 8-sample ground ring, ceiling, capsule sweep, 2 warm-ups per frame | Both as `ICameraCollisionProvider`s: authored collision (a plug-in source on BMT's machinery) when the source has it, visual triangles (Shared) as the explicit policy otherwise | Authored collision is truer; visual triangles cover sources without it | `CreateGeometryCollisionProvider` works on worlds; a world document's `Collision` works in previews |
| C23 | Camera input | `NativeSceneCameraInput` (orbit, fly, walk, named views, authored cameras, projections, framing) on `ViewportCameraInput` | `FlythroughCameraController`, ortho, iso and trimetric presets, key commands, door warp | `ViewportCameraInput` (the S4.2 merge) plus BMT's projection presets (S4.4) and key commands as plug-in commands plus Shared's authored cameras and named views | The union | Both |
| C24 | Streaming | None: the whole document is resident | Cell streaming: Chebyshev square, terrain 3 ms, references 2 ms, retain radius | BMT's scheduler over the S1 `IWorldSceneChunkSource` | Scale | A large document streams through the same scheduler; one model is one chunk |
| C25 | Capture, thumbnails, reproducible state | `NativeSceneCapture` (request, background alpha, clip time, layers, frame from rest, 16,384 maximum, 256 MiB readback budget), `CaptureFrame`, `SceneCaptureState` (JSON), `NativeSceneThumbnailProducer` with cache identity | `Profiler_CaptureSceneAsync` (offscreen, quiescence, shadow priming, 16,384 maximum), motion captures, top-down, export tiles, SHA-256 fingerprints | One offscreen path on the one frame body: Shared's request, state and budget model with BMT's quiescence, priming, motion and tiling | Reproducible, exact captures for both | `SceneCaptureState` gains optional world fields so a world view is reproducible from the GUI (Q18); scene captures gain motion sequences |
| C26 | Diagnostics | Snapshot revisions and presentation proof, `Direct3D12Trace`, cleanup failure counts | `FrameProfileAccumulator`, GPU timestamps, stage timings, HUD, 37 `Profiler_*` members, JSONL trace | Both on every view | Each covers what the other lacks | `Diagnostics` on the scene surface; snapshot and proof on the world surface |
| C27 | Device removal | Stop rendering, no implicit recovery, 7-check probe | DRED log; surface recreated after removal during resize | Shared's semantics plus DRED logging | Proven behavior plus diagnostics | Both |
| C28 | Threading | UI thread; thread checks before resource and ownership changes | UI thread guarded by `_ownerThreadId`; `NonPumpingParallel` only (never `Parallel.For`, which pumps COM and crashes with 0xc000027b) | Both rules | Both prevent known failures | Both |
| C29 | Accessibility and localization | Automation peers (`NativeSceneViewAutomationPeer`, `NativeViewportAutomationPeer`), dotted ids, `en-US.json` keys | World tab 3D: neither (hard-coded English) | Shared's | Project rules | World hosts get peers and keys |
| C30 | Verification | ControlGallery probes (scene view, selection, the pipeline feature family, transmission, multisample, raster inspection, recording, viewport lifecycle and removal, camera, animation and inspection galleries, world viewer) | Profiler scenarios and captures, source contracts, `ShaderPermutations` coverage tests | Both suites run against the merged renderer; new gallery probes for world-side features (streaming, instancing, an HDR set) and profiler runs over documents | No-loss in both directions | Both |

Capabilities that exist on one side only, and how the other surface reaches them:

- World side only: streaming, instancing and indirect submission, per-game shader sets, HDR and tonemap, sun shadows,
  point lights, fog, terrain and water features, ray picking, authored collision, projection presets, frame
  diagnostics. The scene surface reaches them by giving its `NativeSceneInput` a plug-in (shader set, environment,
  features), by declaring a streaming input, and through a new `Diagnostics` member. Nothing changes for a consumer
  that does neither.
- Scene side only: leased inputs and two-phase replacement, fault states and presentation proof, hard per-view limits,
  explicit material admission, raster inspection, plan maps (`CreatePlanMap`), the playback API, authored cameras and
  named views, reproducible capture state, thumbnails with cache identity, automation peers and localization. The world
  surface reaches them through the same members, implemented once on the merged renderer.

### 2.3 Object model (v2: new)

```
RenderDevice            one per window (lease-owned through Direct3D12Graphics) or per headless job
  pools shared by every view: descriptor heaps, upload ring, deletion queue, geometry arena,
  texture cache, mesh cache, pipeline caches (keyed by source identity and content key; charged per view)

NativeSceneRenderer     one per view; the merged renderer
  implements INativeSceneRenderer   the scene surface (NativeSceneView's API)
  implements IWorldSceneRenderer    the world surface (BMT's renderer API)
  implements INativeViewportRenderer (through Direct3D12RenderContext)
  one frame body: Live | Capture | Thumbnail | TopDown | ExportTile

WinUI hosts             NativeSceneView (scene surface)   WorldViewport3D (IWorldScenePresenter, world surface)
Headless users          NativeSceneCapture, NativeSceneThumbnailProducer, BMT CLI renders, profiler captures
```

Both surfaces read and write the same state: a world loaded through the world surface has a `Snapshot`, a
`CaptureState`, inspection domains and collision providers from the scene surface; a document loaded through the scene
surface can take a plug-in's shader set, environment and features from the world surface.

### 2.4 Project layout (v2)

| Project | TFM | Contents |
|---|---|---|
| NEW `Multitool.Shared/src/Slfx77.Multitool.Rendering.Direct3D12/` | net10.0 (Vortice, no WinUI) | `RenderDevice`; `NativeSceneRenderer` with both surfaces; the mechanisms of section 2.5 from both sides; the portable scene-surface types moved from `Slfx77.Multitool.WinUI.Direct3D12` (Q1, Q5); the `neutral` shader set |
| existing `Slfx77.Multitool.WinUI.Direct3D12.Shaders` | net10.0 | Unchanged home of `ShaderCompiler`, `ShaderPipelineCache`, `ShaderPipelineResources`, `NativeFrameRecorder`, `NativeBufferBlocks` |
| existing `Slfx77.Multitool.WinUI.Direct3D12` | net10.0-windows | WinUI hosts and controls: `Direct3D12Graphics` (lease owner over `RenderDevice`), `NativeSceneView`, `NativeScenePreview`, `NativeScenePresenter`, camera, render, animation, inspection and diagnostic controls, `WorldViewport3D` with its HUD and settings; type forwards for the moved types |
| existing `Slfx77.Multitool.WinUI` | net10.0-windows | `NativeViewport`, `ViewportCameraInput`, `WorldViewerHost` (unchanged contracts) |
| BMT `Core/Formats/Nif/Rendering/**` | net10.0 + windows | The Bethesda plug-in (section 2.6) |
| BMT `Core/Rendering/Classic/<Game>/` (new) | net10.0 | Classic plug-ins: Arena, Daggerfall, Battlespire, Redguard, Shadowkey, each with its shader set and material routes |

The core is portable because both sides need it headless: BMT's CLI renders sprites and NPC heads through the device on
net10.0, and Shared's `NativeSceneCapture` and thumbnail producer have no reason to require WinUI.

### 2.5 What comes from each side (v2)

From BMT (as v1, now one half of the merge):

| BMT source | Merged type (in `Slfx77.Multitool.Rendering.Direct3D12`) | Change on the way |
|---|---|---|
| `GpuDevice12`, `GpuAdapterPolicy` | `RenderDevice` creation, `RenderAdapterPolicy` | Inside Shared's lease and retirement model (C1, C2) |
| Descriptor, ring, staging, upload, deletion, recorder, fence, pins, retirement types | `RenderDescriptorAllocator`, `RenderUploadRing`, `RenderUploadQueue`, `RenderDeletionQueue`, residency pins | Namespace; the deletion queue serves Shared's retirement contract |
| `GpuGeometryArena12` family, `GpuTerrainArena12` family | `GeometryArena`, `ChunkArena` | Payload layout becomes a parameter |
| `GpuTextureCache12` and payload types, solid textures, disk cache | `TextureResidencyCache` over `IRenderTextureSource` | NIF path resolution and DDX decode stay in BMT behind the source |
| `ReferenceMeshCache12`, `ReferenceDecodedMesh12`, `CachedSubmesh12`, `CachedCellMesh12`, `BatchMeshSnapshot`, `MeshMaterialization*`, `ReferenceDecodedMeshDiskCache12` | `MeshResidencyCache`, `RenderMeshData`, `RenderSubmeshData`, `MeshDiskCache` | Decode through `IRenderMeshSource`; payload version owned by the source |
| Generic parts of `ReferenceRenderer12`, the opaque and blended policy types | `InstanceRenderer`, `InstanceBatchRegistry`, `SubmissionPacket`, ordering policies | Bethesda branches move to the plug-in |
| `ReferencePipelineFactory12`, recipes, render state, construction transaction, `GpuRootSignature12` | `MaterialPipelineFactory`, `RenderPipelineRecipe`, `RenderRootLayout` | Routes from the shader set; PSO cache `ShaderPipelineCache<RenderPipelineKey>` |
| `ShadowMapRenderer12`, cascade policy, PCF | `ShadowCascadeRenderer` | Light from the environment source |
| `GpuOffscreenSceneTarget12` | merged into `OffscreenRenderTarget` | Joined with Shared's offscreen target and readback (below) |
| `GpuTonemapPass12` mechanism | `TonemapPass` | Shader and constants from the set and environment |
| Overlay renderers (cell grid, collision lines, export framing, validators) | `DebugOverlayRenderer` | Navmesh data from the plug-in as line lists |
| `GpuTimestampProfiler12`, memory monitors, `FrameProfileAccumulator`, stage timing | `FrameDiagnostics` | S4.8 surface on both hosts |
| `WorldView3DControl.Frame` body, `SceneCapture` and `TopDown` render paths (one body after R1) | the merged frame body | All output modes |
| `Cells`, `VisibilityCylinder`, camera-relative origin | `WorldStreamingScheduler`, `RenderOrigin` | Chunk source is the S1 `IWorldSceneChunkSource` |
| `GroundRaycast`, `Rendering/Walk` generic types, the World tab ray picker | `WorldCollisionQuery`, `WorldPicker` | Havok-first policy becomes a plug-in collision source |

From Shared's `NativeSceneView` stack (v2: new; files under `src/Slfx77.Multitool.WinUI.Direct3D12/Scenes/` unless
noted; portable logic moves into the core, WinUI-bound code stays in the hosts):

| Shared source | Merged role | Change on the way |
|---|---|---|
| `Direct3D12Graphics`, `Direct3D12GraphicsLease`, `Direct3D12GraphicsProvider`, `Direct3D12Device` (root of the project) | Device ownership, leases and retirement (C2) | `Direct3D12Graphics` owns a `RenderDevice` instead of its own device (R6) |
| `NativeSceneController` (1,808 lines), `NativeSceneRequest`, `PreparedScene` | Input claim and release, two-phase replacement, staleness, the state machine (C4, C5) | Split into collaborators when moved (portable parts to the core); one viewport per request disappears |
| `NativeSceneInput`, `NativeSceneAppearance`, `NativeScenePreparationOptions`, `NativeSceneLimits` (with `SceneRenderBudget`), `NativeSceneViewSnapshot`, `NativeSceneViewState`, `NativeSceneInspectionSnapshot`, `NativeSceneCaptureRequest`, `NativeSceneCapture` | The scene surface's public types | Moved to the core with type forwards (Q1, Q5); additive members only |
| `NativeSceneMaterialAdmission`, `NativeSceneAnimationAdmission`, Shared Core `SceneValidation` | Explicit admission for every route (C6, C15) | Extended to plug-in routes |
| `ScenePngAdmission`, `SceneAuthoredMipAdmission`, `SceneTexturePixels`, `SceneGray16Pixels`, texture planning types | Texture decoders as an `IRenderTextureSource` (C10) | Upload through BMT's cache |
| `SceneInspectionTargets`, `SceneRasterInspectionResults`, `SceneInspectionCandidates`, the inspection PSOs | Raster inspection (C20) | Uses the device heaps |
| `ScenePlaybackClock`, `ScenePlaybackRenderer` timing, `NativeScenePlaybackSession` | Playback (C8) | Uploads through the ring |
| `ScenePresentationNormals` | Facing-joint normals (C19) | Unchanged |
| `NativeSceneGeometryCollisionProvider` | Visual-triangle collision (C22) | Also over worlds |
| `SceneDrawOrder`, `SceneClipVolume` | The `neutral` set's pass order; document culling feeds BMT's cull | Pinned by the pipeline probes |
| `SceneSelectionOverlay` | The one selection overlay (C21) | Joined with `SelectionHighlightRenderer12` |
| `SceneOpaqueSnapshot`, `SceneMultisampling` | Opaque-snapshot service and MSAA selection (C16) | Shared with water |
| `Direct3D12OffscreenTarget`, `Direct3D12TargetReadback`, `NativeSceneCapturePixels` | `OffscreenRenderTarget` and readback (C25) | Joined with `GpuOffscreenSceneTarget12` |
| `NativeSceneThumbnailProducer`, `NativeSceneThumbnailIdentity` | Thumbnails (C25) | Identity rule in gate B |
| `Scenes/Shaders/Scene.hlsl` (662 lines), `SceneShaderConstants`, `SceneGpuVertex` | The `neutral` shader set and its ABI (section 3.5) | Compiled once per device |

Retired on the scene side once its replacement passes gate B: `SceneRenderer`, `ScenePipelineResources` and
`SceneShaderCompiler` (per-scene compilation), `SceneGeometryBuffers`' per-instance upload-heap banks, the per-owner
descriptor heaps in `SceneTextureResources`, and the one-viewport-per-request structure of `NativeSceneRequest`.

### 2.6 What stays in BMT (the Bethesda plug-in)

NIF decode and material semantics (the route table that maps shader property flags to shader routes), NIF texture
resolution and DDX/DDS decode, LAND terrain format and LTEX resolution, water, sky and climate, weather and image space,
grass and SpeedTree, actors, FaceGen and NPC assembly, NIF particles and animation, Havok collision extraction, the ESM
chunk source over `WorldViewData` (Q9, decided), per-reference decorators (MODS swaps, emittance, activator state),
Bethesda HUD lines and key commands, the profiler fixtures, every HLSL file under `Gpu/Shaders/**` (with
`ShaderPermutations` and its coverage tests), and the CLI sprite renderer (on the shared `RenderDevice`).

### 2.7 Interfaces (v2)

All types live in `Slfx77.Multitool.Rendering.Direct3D12` unless noted; the moved scene-surface types keep their
current namespace (Q1). Signatures are the design target; each slice's claim fixes the member set.

```csharp
// Device: one per window (lease-owned) or per headless job.
public sealed class RenderDevice : IAsyncDisposable
{
    public static RenderDevice Create(RenderDeviceOptions options, IRenderLog? log = null);
    public RenderAdapterInfo Adapter { get; }          // name, vendor, WARP flag, video memory, DRED availability
    public RenderDeviceBudgets Budgets { get; }
    public int FramesInFlight { get; }
    public RenderUploadQueue Uploads { get; }
    public RenderDeletionQueue Deletions { get; }
    public RenderDescriptorAllocator Descriptors { get; }
    public ValueTask DisposeAsync();
}
public sealed record RenderDeviceOptions(RenderAdapterPolicy Adapter, RenderDeviceBudgets Budgets,
    bool EnableDebugLayer = false);
public enum RenderAdapterPolicy { HardwareOnly, PreferHardwareThenWarp }
public sealed record RenderDeviceBudgets(int FramesInFlight, long MinimumRingBytesPerSlot,
    long MaximumRingBytesPerSlot, int ShaderVisibleDescriptors, int PersistentDescriptors, int DeletionLatencyFrames)
{
    public static RenderDeviceBudgets WorldView { get; }  // 2, 16 MB, 512 MB, 131,072, 49,152, 2 (BMT today)
}

// The merged renderer: one object, both surfaces.
public sealed class NativeSceneRenderer : INativeSceneRenderer, IWorldSceneRenderer, IAsyncDisposable
{
    public NativeSceneRenderer(RenderDevice device, NativeSceneRendererOptions options);
}

// Scene surface: NativeSceneView's public API, now the renderer's own (member for member).
public interface INativeSceneRenderer
{
    NativeSceneViewSnapshot Snapshot { get; }
    NativeSceneInspectionSnapshot Inspection { get; }
    event EventHandler? StateChanged;
    Task<bool> ReplaceAsync(Func<CancellationToken, Task<NativeSceneInput>> acquire,
        NativeScenePreparationOptions preparation, NativeSceneAppearance appearance, NativeSceneLimits limits,
        CancellationToken cancellationToken);
    Task ClearAsync();
    void SetAppearance(NativeSceneAppearance appearance);
    void SetWireframe(bool wireframe);
    // playback: SampleRest, Seek, SeekPlayback, Play, SeekTimeline, PlayTimeline, Pause, Stop
    // inspection: ConfigureInspection, TryInspect, CreatePlanMap, TryRestoreInspection, BackInspection, ClearInspection
    // collision: CreateGeometryCollisionProvider (both overloads)
    // capture: CaptureFrame, CaptureState
    FrameDiagnostics Diagnostics { get; }              // v2 addition from the world side
}

// World surface: BMT's renderer API, with the scene side's input, state and capture semantics.
public interface IWorldSceneRenderer
{
    Task<bool> SetWorldAsync(Func<CancellationToken, Task<WorldSceneInput>> acquire, IRenderPlugin plugin,
        WorldRendererOptions options, CancellationToken cancellationToken);   // leased, two-phase, as ReplaceAsync
    WorldFrameResult RenderFrame(in WorldFrameRequest request, IRenderTarget target);
    IReadOnlyList<WorldPickHit> Pick(in WorldPickRequest request);          // ray (default) or raster
    void SetHighlight(ulong? elementId);
    bool IsElementResident(ulong elementId);                               // NavigateToElement deferral
    WorldRendererReadiness Readiness { get; }                              // preparing, streaming, quiescent
    FrameDiagnostics Diagnostics { get; }
    // shared with the scene surface on the same object: Snapshot, StateChanged, Inspection, CaptureState,
    // CaptureFrame, CreateGeometryCollisionProvider
}

// Inputs. NativeSceneInput keeps its constructors and CreateInSourceCoordinates; v2 adds init-only members.
//   NativeSceneInput.Plugin   (IRenderPlugin?, null = neutral)    from the world side
//   NativeSceneInput.Streaming (bool, large documents stream)      from the world side
public sealed class WorldSceneInput : IAsyncDisposable
{
    public WorldSceneInput(WorldScenePresentation presentation, IAsyncDisposable? sourceOwner = null);
    public WorldScenePresentation Presentation { get; }
}

// What a consumer plugs in for one game (or for neutral ModelDocument shading).
public interface IRenderPlugin
{
    string ShaderSetId { get; }                         // "fnv", "oblivion", "battlespire", "neutral", ...
    IRenderShaderSet Shaders { get; }
    IRenderMeshSource Meshes { get; }
    IRenderTextureSource Textures { get; }
    IReadOnlyList<IWorldRenderFeature> Features { get; } // terrain, water, sky, grass, particles; may be empty
    IWorldEnvironmentSource Environment { get; }
    IWorldInstanceDecorator? Decorator { get; }          // per-element consumer state by WorldSceneInstance.Id
    IWorldCollisionSource? Collision { get; }            // authored collision; null = visual triangles
}

// Per-game shader set: the only place shader files are chosen.
public interface IRenderShaderSet
{
    IShaderSourceProvider Sources { get; }               // existing Shared contract
    RenderRootLayout RootLayout { get; }                 // the set's ABI (root parameters, static samplers)
    RenderColorPipeline ColorPipeline { get; }           // Ldr (neutral) or Hdr with the set's tonemap
    RenderShaderProgram Resolve(RenderPassKind pass, in RenderMaterialRoute route);
    IReadOnlyList<RenderShaderPermutation> Permutations { get; } // inventory for compile-coverage tests
}
public enum RenderPassKind { Sky, Terrain, OpaqueInstanced, OpaqueDirect, AlphaTested, Blended, Transmission, Shadow,
    Water, Billboard, Overlay, Inspection, Tonemap, Post }

// Mesh decode: called on worker threads, results cached by key.
public interface IRenderMeshSource
{
    int PayloadVersion { get; }                          // disk-cache invalidation
    ValueTask<RenderMeshData?> LoadAsync(RenderMeshKey key, CancellationToken cancellationToken);
}
public readonly record struct RenderMeshKey(string SourceIdentity, string ModelKey);
public sealed class RenderMeshData
{
    public IReadOnlyList<RenderSubmeshData> Submeshes { get; }
    public RenderBounds LocalBounds { get; }
    public RenderCollisionData? Collision { get; }               // triangles for picking and walk
    public long CpuBytes { get; }                                // admission and LRU accounting
}
public sealed class RenderSubmeshData
{
    public RenderVertexLayout Layout { get; }            // versioned: BMT's 60-byte layout, the neutral 152-byte layout
    public ReadOnlyMemory<byte> Vertices { get; }
    public RenderIndexFormat IndexFormat { get; }        // UInt16 (BMT today) or UInt32 (ModelDocument)
    public ReadOnlyMemory<byte> Indices { get; }
    public RenderMaterial Material { get; }
    public RenderSkinBinding? Skin { get; }
}
public sealed class RenderMaterial
{
    public RenderMaterialRoute Route { get; }            // shader route id, alpha mode, blend, cull, winding, depth
    public IReadOnlyList<RenderTextureBinding> Textures { get; } // slot -> texture key + sampler
    public ReadOnlyMemory<byte> Constants { get; }       // the route's constant block, opaque to the core
    public ulong SortKey { get; }
}
public interface IRenderTextureSource
{
    ValueTask<RenderTexturePayload?> LoadAsync(RenderTextureKey key, CancellationToken cancellationToken);
}

// Frame-graph participant for consumer features (terrain, water, sky, grass, particles).
public interface IWorldRenderFeature : IAsyncDisposable
{
    RenderPassKind Pass { get; }
    void Prepare(in RenderPrepareContext context);
    void Update(in WorldFrameUpdateContext context);     // streaming and uploads within the frame budget
    void Record(in WorldPassContext context);
    void AppendStatistics(ICollection<KeyValuePair<string, string>> lines);
}

// Lighting and atmosphere per frame (BMT: climate, weather, image space; neutral: NativeSceneAppearance).
public interface IWorldEnvironmentSource
{
    WorldEnvironmentState Evaluate(in WorldEnvironmentQuery query);
}

// Consumer state per placed element, without copying the consumer's records.
public interface IWorldInstanceDecorator
{
    bool TryDecorate(ulong elementId, string modelKey, ref RenderInstanceState state);
}

public readonly record struct WorldFrameRequest(CameraFrame Camera, double TimeSeconds, float DrawDistanceCells,
    WorldVisibilityFilter Visibility, RenderFrameMode Mode);   // Live, Capture, Thumbnail, TopDown, ExportTile
```

`IRenderTarget` has two implementations: the swap-chain target reached through Shared's `Direct3D12RenderContext` (the
`INativeViewportRenderer` seam `Slfx77.Multitool.NativeRendering.Sample` demonstrates) and `OffscreenRenderTarget` for
captures, thumbnails, top-down rasters and export tiles.

Generic versus plug-in by World tab behavior (parity rows): device, surface and loop N1-N12 core and host; camera and
input O1-O13 host (S4.2) with consumer key commands; projections P1-P4 host (S4.4); streaming Q1, Q2 core scheduler, Q3
terrain feature on the core arena, Q4 core instance renderer, Q5 environment and features (plug-in), Q6 overlays core
drawing with plug-in data, Q7 plug-in; picking R1-R5 core with plug-in collision, R6 core query over plug-in collision
data; HUD S1r-S6r host shell plus plug-in lines; export and captures T1-T5 core; profiling U1-U3 core plus plug-in
fixtures; lifecycle V1-V3 host with Shared's retirement contract.

## 3. How ModelDocument scenes enter the renderer

### 3.0 What the classic adapters produce today

`ClassicWorldSource` (`Core/Worlds/ClassicWorldSource.cs:33`) wraps one adapter per game; each game's
`*WorldSceneContent : IWorldSceneContentProvider` resolves model keys through its scene reader with
`ModelReadPurpose.Preview` and returns no sprites. No BMT world source sets `Billboards`, `Lights`, `WaterPlanes` or
`ChunkSource`: flats live inside the ModelDocument and lights stay native rows of the model.

| Game | Units (Assumed) | World up | Instances | Collision, motion, start |
|---|---|---|---|---|
| Arena (`ArenaWorldSceneBuilder.cs:46-63`) | 1/64 m (128 units per voxel) | +Y; basis +Y up, -Z forward, -X right | 1, identity | `ArenaVoxelCollision`; eye 60 native units; MHDR start facing north |
| Daggerfall dungeon (`DaggerfallDungeonSceneBuilder.cs:94-109`) | 1/10,240 m | +Y | 1, identity | none; start marker |
| Daggerfall exterior (`DaggerfallExteriorSceneBuilder.cs:97-124`, uncommitted) | 1/10,240 m | +Y | one per RMB slot, `BlockTransform(col,row)` | none; automap open pixel, eye 64 block units |
| Battlespire (`BattlespireWorldSceneBuilder.cs:125-140`) | 2^-14 m | +Y | 1, identity | none; first start, restart, rstart or bstart FLAD |
| Redguard (`RedguardWorldSceneBuilder.cs:109-130`) | 1/20,480 m | +Y | 1, identity | `RedguardTerrainCollision`; eye from `WorldSceneCameraPlan` |
| Shadowkey (`ShadowkeyWorldSceneBuilder.cs:92-116`) | 1/512 m | +Z (zone basis +Z up, -Y forward) | 1, identity | none; open cell nearest the centre |

Readers (`BethesdaSceneRegistration.CreateReaders`, plus `ShadowkeyZoneModelReader`): XnGine documents use the
2026-10-06 half turn (points (X, -Y, -Z), stored corner order, determinant +1, `normalizedByReader: true`, rule
`bmt.xngine.faces-stored/1`). Materials are `MetallicRoughness` with metallic 0 and roughness 1, double-sided, opaque
(alpha cutoff 0.5), one Repeat sampler; solid colors carry no image. Images are 8-bit indexed `SceneImageSource`s with
the original bytes, an indexed PNG standard payload (tRNS only when the palette has transparent indices) and a palette
index. Palettes sit in `ModelDocument.Palettes`: `.COL` as Rgb8; Battlespire as X555 from HICL with the CMAP and the
32 x 128 HTBL kept as `AuxiliaryTables` (`bmt.bsi.cmap/256xrgb6`, `bmt.bsi.htbl/32x128xu16le-x555`) and never applied
today. Vertex color is always one; XnGine meshes carry vertex normals, while `.3DC`, Arena, Redguard terrain and
Shadowkey use flat normals. Flats are sub-documents whose node carries a typed `SceneBillboard` (CameraPlane, axis
locked to +Y, front +Z, document axis frame) and no legacy presentation: Daggerfall flats use index 0 transparent
(`Mask`, 0.5; TEXTURE.210 unlit; TEXTURE.199 editor flats in a default-off layer), Battlespire and Redguard flats are
opaque and centred. Shadowkey's sky node still uses the legacy `SceneNodePresentation(isSky: true)`. Optional layer
sets (`lights`, `markers`, `collision`, `editor`, `terrain`) default off.

### 3.1 One decode path

`ModelDocumentMeshSource : IRenderMeshSource` (in the core) turns a `ModelDocument`'s primitives into
`RenderMeshData` once per model key. Classic adapters already resolve `WorldSceneInstance.ModelKey` to a
`ModelDocument` through `WorldSceneDocument.Content` (the scene readers under `src/BethesdaMultitool/Core/Modeling/Scene/`),
so no second decoder exists. The rest pose is evaluated with `ScenePoseEvaluator.CreateInSourceCoordinates`; animated
models (skins, morphs, flipbooks, facing joints) keep Shared's `ScenePresentationWorkspace.CreateForPose` evaluation
and upload their posed buffers per frame, which is what `NativeSceneView` does today, so AWE and NMT animation keeps its
evaluator. A world places each model by reference however many times it occurs (`WorldSceneInstance`), and the
instance renderer batches them: the `ModelSceneComposer` 4,096-placement composition and `WorldSceneCompositionPlan`
cap disappear from the presenter's path (the presenter itself is re-hosted, R7).

### 3.2 Units and basis, explicitly

The renderer works in one internal frame, BMT's: right-handed, +Z up, document units. A scene declares how its numbers
map onto that frame, and the renderer applies exactly that mapping once:

- `RenderSpace` is built from declared metadata only: `WorldSceneDocument.WorldUp`, `WorldSceneDocument.Units`
  (`SceneUnits.MetersPerUnit`, `Provenance`, `Evidence`), and for a single-model preview the model's
  `ModelDocument.Units` and `ModelDocument.SourceBasis` (`Up`, `Forward`, `Handedness`, `NormalizedByReader`,
  `Provenance`).
- `RenderSpace.DocumentToRender` is a proper rotation (determinant +1, no scale) taking the declared up axis to +Z. It is
  composed into each instance's world matrix at upload and into the camera; its inverse converts picks, collision
  results and focus back to document coordinates. Vertex numbers are never rewritten.
- Unit-dependent constants (near plane, eye height unless `WorldSceneDocument.MotionOptions` overrides it, fog
  distances, LOD radii, origin snap, the walk body) are expressed in meters and multiplied by units per meter. Bethesda
  documents at 69.99125 or 69.9904 units per meter reproduce today's constants exactly; this is checked by a test that
  compares the derived constants with the World tab's literals.
- Unknown units (`SceneUnits.Unknown`, provenance Unknown) are accepted only as declared, and scale camera constants
  with the scene bounds (the existing `WorldSceneCameraPlan` rule). A document is never relabeled Unknown to get past a
  check.
- Model and world agree or say why: each model referenced by a world must declare the world's units and basis, or carry
  an explicit `SceneTransformBasis.PostTransform` that the instance transform composes. A mismatch is an admission
  failure with a visible reason, never a silent conversion.
- Handedness: a reflected placement or node (negative determinant) selects the opposite front-face winding for its
  draws (a winding bit in `RenderMaterialRoute`, two PSO variants), the policy Shared already documents for reflected
  faces (`docs/glb-reflected-face-lowering.md`, `docs/blender-reflected-face-culling.md`). The XnGine readers produce
  proper rotations since the 2026-10-06 half turn, so classic world frames are right-handed.
- The strict normalized path (`ScenePresentationWorkspace` default constructor, `SceneValidation.ValidatePose`) stays for
  exporters and is never on the renderer path. The interim `SceneUnits.Unknown` composition in
  `WorldSceneModelComposer` retires with that class in R7.
- Acceptance test: a classic scene declared in its source units and the same numbers declared Unknown produce identical
  geometry and pixels when the camera constants are pinned, and the declared one derives Arena's 60-unit eye and the
  World tab's 112-unit Bethesda eye from its own declarations.

### 3.3 Materials for the classic games

- Palette-indexed textures are uploaded as indices (R8, point sampled) plus a palette resource set keyed by the palette
  identity (CMAP plus HICL and HTBL for Battlespire, owner ruling D-11 2026-10-08, as `XnGineModelPalettes` already
  keys it), not baked to RGBA, because the engines light through those tables: Battlespire's 3D renderer draws the u16
  at `HTBL + 256 * (L >> 9) + t` with L clamped 0..0x3F00 from the entry's last HTBL (RE-27). Where no engine trace
  exists yet the game's shader does a plain palette lookup, and its file header says Assumed.
- Transparency: the palette's transparent index becomes an alpha test in the shader (exact, no filtered bleed).
  Classic textures stay point sampled unless an engine trace says otherwise.
- Flats arrive today as ModelDocument nodes with a typed `SceneBillboard` (section 3.0), and the S1 contract also allows
  `WorldSceneBillboard` (sprite key, anchor, size, anchor fraction, Axial or CameraPlane facing relative to `WorldUp`).
  The core's billboard route treats both the same way: instanced, double-sided quads oriented per frame from the camera
  and the locked axis, never mirrored. Shared Core evaluates typed billboards on the CPU today; the core keeps that
  evaluator for exactness and moves orientation to the vertex shader only if gate C proves identical results.
  Battlespire flats are camera-plane billboards locked about +Y and centred on POSI (RE-28 B1); markers (2,182 of 2,272
  retail FLADs) are never drawn in 3D and appear as map markers. Daggerfall flats follow the FALL.EXE rules already in
  the reader.
- The light tables are read from `ScenePalette.AuxiliaryTables` by their rule identity
  (`bmt.bsi.htbl/32x128xu16le-x555`); a per-game shader set that needs a table declares it, and admission fails with a
  reason when the document lacks it. Nothing infers a table from a palette's shape.
- `SceneMaterial.DoubleSided`, `Unlit`, `AlphaMode`, `AlphaCutoff`, `LightingModel` and vertex color streams map to
  route flags; nothing is approximated silently. Unsupported properties are admission failures with reasons, the way
  `NativeSceneMaterialAdmission` reports them today.

### 3.4 Per-game shaders for the classic games

Each classic game is its own plug-in with its own shader set in BMT, following the existing naming convention
(`Gpu/Shaders/README.md`: game tokens name games, not families): for example `classic_arena.{vert,frag}.hlsl`,
`classic_daggerfall.*`, `classic_battlespire.*`, `classic_redguard.*`, `shadowkey.*`, each registered in
`ShaderPermutations` so the compile-coverage tests fail until it is covered. There is no shared "XnGine" shader. Each
file cites its engine evidence (RE-26 FALL.EXE, RE-27 GAME.EXE, RG-C1 and RG-F2 RG.EXE, the Arena ACD.EXE work) or says
Assumed. The Battlespire lighting rows (HTBL ramp, haze, x87 truncation, `docs/formats/battlespire-bsi-lighting-20261008.md`)
are the first rules beyond a palette lookup.

### 3.5 Neutral ModelDocument shading (AWE, NMT, generic previews)

Shared's current `Scene.hlsl` (662 lines) material model becomes the core's `neutral` shader set, ported with its root
layout so its pixels stay the same: Lambert, unlit and glTF metallic-roughness lighting; base color times vertex color
times an sRGB base texture; authored or derivative tangent bases and the flat-normal fallback; occlusion, emissive with
strength, specular and specular color, IOR, clearcoat, thin-surface transmission over an opaque snapshot with a mip
chain; alpha Opaque, Mask (MSAA coverage), Blend (with an opaque-fragment pre-pass) and Additive; texture transforms
and per-map UV channels. Its ABI is b0 as 56 root DWORDs, an SRV table t0-t10 with a sampler table s0-s10, t11 and t12
for the opaque snapshot, a static clamp sampler s11, and the 152-byte vertex. Its variant space is the existing 64
ordinary PSOs (4 alpha modes x sidedness x winding x sky x wireframe), the outline and downsample PSOs, 8 inspection
PSOs and the lazy sample-frequency transmission family (138 at most). Skinning, morphs, billboards, sky corrections,
flipbooks (node visibility) and facing-joint normals stay CPU evaluated by Shared Core, as today. Its frame graph renders
LDR: a `B8G8R8A8_UNorm_SRgb` scene target, 4x MSAA when supported else 1x, `ResolveSubresource`, no HDR tonemap, exactly
as `NativeSceneView` renders today (decision Q4). What changes underneath is the machinery, not the shading: pipelines
are compiled once per device and shader set (today every adopted scene recompiles `Scene.hlsl`), meshes are shared by
reference with instance batching where the neutral route allows it, and the view shares the window's device instead of
one `NativeViewport` per request. AWE and NMT keep this set until they choose to supply their own.

## 4. Hosts, consumers and the two API surfaces (v2)

### 4.1 Target shape (v2)

- `NativeSceneRenderer` is the one renderer (section 2.3). It implements `INativeViewportRenderer` through
  `Direct3D12RenderContext`, so `NativeViewport` stays the host primitive for every view.
- `NativeSceneView` hosts a `NativeSceneRenderer` and exposes the scene surface exactly as today, plus additive members.
  It is not a facade: its members are the renderer's own scene-surface members, as they are `NativeSceneController`'s
  today.
- `WorldViewport3D` (the S4.3 name) hosts a `NativeSceneRenderer` and implements `IWorldScenePresenter` for
  `WorldViewerHost`: the world surface (a `WorldSceneDocument` with streaming and a game plug-in, the generic HUD and
  settings, picking orchestration, projections) plus the scene surface's snapshot, capture state, inspection and
  collision for its world.
- Headless users (`NativeSceneCapture`, `NativeSceneThumbnailProducer`, BMT's CLI renders and the profiler's captures)
  drive a `NativeSceneRenderer` with an offscreen target.
- `NativeWorldScenePresenter` is re-hosted on the merged renderer in R7 with its API kept (NMT's Levels consume it since NMT
  `17030f26`); `WorldSceneModelComposer` and the composition cap retire once no consumer uses them. `ClassicWorldMapPane`'s
  presenter factory (`ClassicWorldMapPane.cs:199-201`, today `new NativeWorldScenePresenter(graphics)`) becomes
  `new WorldViewport3D(graphics, ClassicRenderPlugins.For(profile))`; BMT's World tab uses the same host with the
  Bethesda plug-in (R4W, then inside `WorldViewerHost` at S7).

### 4.2 The scene surface (`NativeSceneView`'s API) on the merged renderer (v2)

Read from `Scenes/NativeSceneView.cs` and the public types listed, plus the call sites in AWE, NMT and BMT. A checked-in
public API listing of `Slfx77.Multitool.WinUI.Direct3D12` (R0) verifies every row mechanically. "Kept" means the same
signature and semantics on `NativeSceneView` and on `INativeSceneRenderer`; the right column names the merged mechanism
(section 2.2 row).

| Surface | Disposition | Merged mechanism |
|---|---|---|
| `NativeSceneView` ctor, `Configure(Direct3D12Graphics)`, `DisposeAsync`, `StateChanged`, `SetPresentationActive` | Kept | Shared leases and retirement (C2) over the window's `RenderDevice`; `NativeViewport` scheduling (C3) |
| `ReplaceAsync(acquire, NativeScenePreparationOptions, NativeSceneAppearance, NativeSceneLimits, ct)`, `ClearAsync` | Kept | Shared two-phase leased replacement (C5); content enters BMT residency (C9, C10) |
| `NativeSceneInput` (ctor, `CreateInSourceCoordinates`, `Document`, `SceneIndex`, `UsesSourceCoordinates`, source owner) | Kept, extended | Shared ownership; source coordinates (C7); new init-only `Plugin` (shader set, environment, features) and `Streaming` (C24) |
| `NativeSceneAppearance` | Kept | The fixed environment (C17). With a plug-in environment, the appearance supplies camera, lens, background and wireframe only |
| `NativeScenePreparationOptions` | Kept | Shared CPU sample, encoded-image and pixel limits |
| `NativeSceneLimits` | Kept, semantics preserved | Per-view hard caps charged against the device pools (C6) |
| `Snapshot`, `NativeSceneViewSnapshot`, `NativeSceneViewState` | Kept | Shared state machine (C4) with presentation proof over BMT residency (C11) |
| `Inspection`, `ConfigureInspection`, `TryInspect`, `TryRestoreInspection`, `BackInspection`, `ClearInspection`, `NativeSceneInspectionSnapshot` | Kept, extended | Raster inspection (Shared) and ray picking (BMT) (C20); `TryInspect` also on worlds |
| `CreatePlanMap(MapCoordinateSpace, ...)` | Kept | Unchanged math over the posed scene |
| `CaptureFrame`, `CaptureState`, `SceneCaptureState` | Kept, extended | One frame body (C25); optional world fields in `SceneCaptureState` (Q18) |
| `CreateGeometryCollisionProvider` (both overloads) | Kept | Visual triangles (Shared), now also over worlds (C22) |
| Playback (`SampleRest`, `Seek`, `SeekPlayback`, `Play`, `SeekTimeline`, `PlayTimeline`, `Pause`, `Stop`), `NativeScenePlaybackSession`, clip and admission types | Kept | Shared evaluator and clock; uploads through BMT's ring (C8) |
| `NativeScenePreview`, `NativeScenePresentation` (with `CreateCaptureCommand`, `MapCoordinates`, `ResolveVisualWalls`, `PrepareSceneAsync`), `NativeSceneCameraState` | Kept | Composition of the host and its controls |
| `NativeScenePresenter` (`TryShowAsync`, `CaptureCameraState`, `SetPresentationActive`, `ClearAsync`, `PresentationFailed`) | Kept, improved | Presents every document in its declared coordinates (C7): legacy-metadata documents render exactly as before, documents with declared units stop failing (`NativeScenePresenter.cs:573,579` today) |
| `NativeSceneCameraInput` and options, `NativeSceneCameraControls`, `NativeSceneRenderControls`, `NativeSceneAnimationControls`, `NativeSceneInspectionControls`, `NativeSceneSelectionControls`, `NativeSceneDiagnosticControls`, `NativeSceneMapCoordinator` | Kept, extended | `ViewportCameraInput` (C23) gains BMT's projection presets |
| `NativeSceneCapture`, `NativeSceneCaptureRequest`, `NativeSceneCapturePixels`, `NativeSceneThumbnailProducer`, `NativeSceneThumbnailIdentity` | Kept | One offscreen path (C25) with completeness (C11); identity rule in gate B |
| `NativeSceneMaterialAdmission`, `NativeSceneCapabilityException` | Kept, extended | Admission across every plug-in route (C6, C15); capabilities may grow, never shrink |
| New: `Diagnostics` | Added | BMT's frame diagnostics (C26) |
| Internals (`SceneRenderer`, `ScenePipelineResources`, `SceneShaderCompiler`, `SceneGeometryBuffers` banks, per-owner heaps, one viewport per request) | Retired after gate B (R6) | Replaced by BMT's mechanisms (C9, C12, C13, C14); the internals that survive move into the core (section 2.5). Gallery probes that observe internals through `InternalsVisibleTo` move with them |
| `Worlds/NativeWorldScenePresenter`, `NativeWorldScenePresenterOptions` | Kept, re-hosted (R7) | Revised 2026-10-08: NMT's Levels consume them since NMT `17030f26`, so they host the merged renderer with their API kept; BMT's `ClassicWorldMapPane` moves to `WorldViewport3D` |
| `Worlds/WorldSceneModelComposer` | Retired when unused (R7 or later) | Internal to the presenter's old path |

Expected result: no public break for AWE or NMT; additive members only (the one deliberate break planned in v2, the world
presenter family, is withdrawn: NMT now consumes it).

### 4.3 The world surface (BMT's renderer API) on the merged renderer (v2: new)

| BMT World tab capability today | On the merged renderer | Gained from the scene side |
|---|---|---|
| `LoadData(WorldViewData)`, cell grid build (`Cells.cs`) | `SetWorldAsync(WorldSceneInput)` over the ESM chunk source (Q9, decided) with the Bethesda plug-in | Leased input and two-phase replacement (C5); explicit admission (C6) |
| Per-game renderers (terrain, water, sky, grass, particles, actors) | `IRenderPlugin.Features`, `IWorldEnvironmentSource` | Admission reasons for unsupported routes |
| `RenderFrameD3D12` and the capture copy (one body after R1) | `RenderFrame(WorldFrameRequest, IRenderTarget)` with the frame modes | Presentation proof (C11) |
| `TryPickObject`, cycling and history | `Pick` (ray by default) mapped to `InspectionTarget`s; `Inspection` | Raster picks on request (C20); inspection domains shared with 2D |
| Selection highlight | `SetHighlight`; one overlay renderer (C21) | None (same origin) |
| Walk (`GroundRaycast`) | `ICameraCollisionProvider` from the plug-in's authored collision | Visual-triangle fallback (C22) |
| HUD statistics, `FrameProfileAccumulator`, GPU timestamps, 37 `Profiler_*` members | `Diagnostics` (S4.8) and plug-in statistics | `Snapshot` states and revisions (C4, C26) |
| Profiler capture, motion captures, top-down, export tiles | Frame modes on the one body; `CaptureState` | Reproducible `SceneCaptureState` with world fields (Q18); Shared's capture budgets |
| Asset watch rebuild | Source generation change, re-acquired through the lease | Retirement safety (C2) |
| Own device, own swap chain, WARP fallback | `RenderDevice` through the window's lease; adapter option (Q3) | Uncertain-retirement and device-removal semantics (C2, C27) |
| No automation peers, hard-coded English | `WorldViewport3D` peers and `en-US.json` keys | C29 |

### 4.4 Consumers that move (v2: order changed by Q6)

- BMT, first: `ClassicWorldMapPane.cs` (R7, classic worlds), the World tab (R4W), then `BethesdaSceneViewerControl` and
  its classic asset previews (R8), and `AssetBrowserTab.Shadowkey.cs`, `ShadowkeyNativeCapture.cs`,
  `ShadowkeyNativePresentation.cs` (R6 and R8).
- After the foundation agrees (R6): AWE (pin `69c3d9f7`): `App/NativeCapture.cs`, `App/Helpers/NativeModelPresenter.cs`,
  `ModelThumbnailSource.cs`, `ArchiveModelThumbnailSource.cs`, `App/Tabs/ArchiveTab.Models.cs`, `RecoveryTab.xaml`,
  `ModelsTab.xaml(.cs)`, `LevelsTab.xaml(.cs)`, `Core/Formats/Mesh/Conversion/ModelThumbnailPreparation.cs`. NMT (pin
  `52c3ca37`): `App/Tabs/MeshConverterTabPreview.cs`, `MeshConverterTab.xaml`, `MeshBrowserThumbnailProducer.cs` and
  the Models/Levels native DDM previews and thumbnails delivered on 2026-10-08. They change no code (the API is kept);
  they adopt at their next pin bump.
- Shared: ControlGallery `Rendering/*` probes and `Worlds/WorldViewerProbeWindow.cs`;
  `tests/Slfx77.Multitool.WinUI.Direct3D12.Tests` (`NativeSceneInputTests`, `NativeSceneCameraInputOptionsTests`,
  `NativeSceneViewSurfaceTests`, `NativeSceneThumbnailIdentityTests`). `tools/Slfx77.Multitool.NativeRendering.Sample`
  uses only `INativeViewportRenderer` and `Direct3D12RenderContext` and is unaffected.

### 4.5 What must be asked of the foundation (v2)

The foundation owns `Scenes/**` by default, NMT adopted it on 2026-10-08, and `04edf8e0` changed `Scenes/**` and
`Worlds/**` the same day. Ask at R0, with this design:

1. Agreement that `NativeSceneView`'s implementation merges with BMT's renderer in a new portable project, and that its
   portable types move there with type forwards (Q1, Q5).
2. Whether R5 may move the scene-side mechanisms of section 2.5 out of `Scenes/**`. If not yet, R5 builds the merged
   scene surface from donor copies and the originals retire in R6 (the ledger already requires the old renderer to stay
   until parity passes, so the duplication is bounded and documented).
3. A freeze window on `src/Slfx77.Multitool.WinUI.Direct3D12/Scenes/**`, `Worlds/**` and the `Direct3D12*` root files
   during R6.
4. Who runs the AWE and NMT acceptance at their pin bumps, and whether thumbnail identities may change once.
5. The fate of its uncommitted deletion of `src/Slfx77.Multitool.WinUI.Direct3D12/LICENSE.BMT.txt` (canonical working
   tree, 2026-10-08), since the merged code needs a BMT MIT notice beside it.
6. R7 re-hosts `NativeWorldScenePresenter` on the merged renderer with its API kept (revised 2026-10-08: NMT's Levels consume it
   since NMT `17030f26`), announced in claim L; which members NMT uses decides what must stay source compatible.
7. The foundation's active Direct3D12 scene work (the view-depth offset claim, 2026-10-08: SceneRenderState, shader constants,
   pipeline variants, inspection depth pairs) lands before R5 copies or moves the scene-side mechanisms; R6's freeze window
   is scheduled with the foundation.

### 4.6 The foundation's answers (mailbox, 2026-10-09)

The foundation answered all six questions of section 4.5 (INTER-SESSION.md, "Renderer merge R0 response" and "Renderer
merge R0 answers confirmed", 2026-10-09):

1. Agreed: the scene and world implementations merge into the portable `Slfx77.Multitool.Rendering.Direct3D12` project,
   both public surfaces preserved, with type forwarding where assembly identity changes.
2. R5 may MOVE the scene mechanisms (no second maintained donor implementation) now that the view-depth/inspection
   component has landed (native `09f6610c`, contract/export `2f265c18`); preserve both published APIs, source ownership
   and retryable retirement.
3. No R6 freeze is active: the foundation announces an exact source/payload checkpoint and freeze after its native gates,
   and owns the AWE and NMT pin adoption and consumer acceptance.
4. NMT `NativeLevelPreview` relies on the presenter's `View`, `SceneView`, `SettingsPanel`, `StateChanged`, `IsReady`,
   `Failure`, `SetPresentationAsync`, `CaptureCamera`, `TryApplyCamera`, `SetPresentationActive`, `ClearAsync` and
   retryable `DisposeAsync`, and current NMT Models also on `NativeWorldScenePresenterOptions.InitialMode` (Orbit for
   Models, the default Fly for Maps; this corrects the R0 consumer listing, which found no use of the options type).
   Preserve source coordinates, source-owned input retirement, inspection and navigation, camera continuity, visibility
   and wireframe options, and the entire published presenter API for every consumer.
5. One explicitly versioned thumbnail recipe/cache invalidation is acceptable if rendering changes.
6. The uncommitted `LICENSE.BMT.txt` deletion stays: owner-authored eligible code moves to 0BSD under the accepted plan,
   so no restrictive notice is restored merely because code came from BMT; genuine imported MIT or other obligations
   remain and are identified per extracted file in an ownership audit before adoption (DDXConv is Kran's MIT code and stays
   in BMT).

Related, the same day: Bethesda's interim world presenter layer-set lowering (`8ba0d788`) made the classic worlds admissible
to the native stack and found that the native `SceneRenderer` draws statically hidden nodes unless the document carries a
view-dependent effect (reported to the foundation; the lowering removes hidden geometry instead of relying on it).

## 5. No-loss gates

Instruments that exist:

- `src/BethesdaRendererProfiler`: a WinUI app hosting the real `WorldView3DControl` (`Program.cs:55`). Live profile:
  `--input`/`--data-dir`, `--load-order`, `--asset-data-dir`, `--duration-seconds`, `--profile-output`,
  `--profile-jsonl`, `--profile-interval-ms` (2,000), `--profile-settle-timeout-seconds` (scoring starts after four
  clean, unchanged streaming censuses), `--profile-end-capture`, `--stall-threshold-ms` (50), `--gpu-timestamps`,
  `--width`/`--height` (1,450 x 900), `--render-distance`, `--worldspace`, `--camera-motion static|forward|orbit|sweep`,
  `--camera-speed` (2,048 units/s). Capture: `--capture-frame`, `--capture-width`/`--capture-height` (1,920 x 1,080, at
  most 16,384), `--capture-worldspace-name`, `--capture-interior`, `--capture-weather`, `--capture-hour`,
  `--capture-day`, `--capture-animation-time`, `--capture-pitch`, `--capture-yaw`, `--capture-fov`,
  `--capture-center-x`/`-y`, `--capture-z`, `--capture-settle-timeout-seconds` (60 runs, though a doc comment says 120),
  `--capture-motion-frames` with `-yaw-step`, `-pitch-step`, `-orbit-degrees`, `-forward-step`, `-live-frames` (6),
  `--capture-topdown`, `--capture-topdown-batch`. Scenarios (`RendererProfilerScenarioCatalog.cs:57-79`, all FNV):
  fnv-water-night-matrix, fnv-water001-synthetic, fnv-cloud-motion, fnv-celestial, fnv-prospector-neon-bloom,
  fnv-sunlight-dimmer, fnv-adaptation-history, fnv-weather-imagespace-bands, fnv-active-adt-base. JSONL events
  (`RendererProfilerTrace`): `frame-aggregate` (fps median, average, 1% low, p99, stage averages, allocations, managed
  heap, persistent descriptors, VRAM used, budget and peak), `gpu-frame` (per pass and per cascade), `frame-stall`,
  `profile-window`, `capture-image`, `capture-render-path` and others; PNGs are fingerprinted by SHA-256 of the raw
  BGRA and of the file (`CaptureImageFingerprint.cs`). It calls 37 `Profiler_*` members of the control. Exit codes: 2
  bad arguments, 1 scene not ready in 30 s, 3 settle timeout.
- `src/BethesdaMap2DProfiler`: 11 scenarios (`Map2DScenario.cs:10-31`), a text trace of draw, slow-draw, slow-tick,
  cache and top-down events; no percentile aggregation; settled PNGs for topdown-interior and topdown-speedtree.
- `tools/Run-DmpTopDownCorpus.ps1` (top-down batch over every DMP), `tools/Rerender-AttributionAffected.ps1`.
- Untracked A/B drivers in `scratchpad/live_profiles/` (2026-08-31): `run_live.ps1` (stale repository root) and
  `compare_ab.ps1`, which already demands exact `pixelSha256` equality under `-RequirePixelParity`.
- Image comparison: only the profiler scenario `CompareImages` (`MainWindow.Scenarios.cs:720-769`: changed-pixel count
  and byte-luma deltas); no SSIM, PSNR or golden-image tests anywhere.
- Shared ControlGallery routes (`tools/Slfx77.Multitool.ControlGallery/App.xaml.cs:78-173`): `--native-scene-view-probe`,
  `--native-scene-selection-probe`, `--native-scene-atomic-probe`, `--native-scene-buffer-probe`,
  `--native-scene-pipeline-probe` and its feature variants (`--native-scene-additive-probe`, `-uv-`, `-mip-`,
  `-authored-mip-`, `-png16-`, `--scene-pipeline-ior`, `-specular-`, `-emissive-`, `-derivative-`, `-flat-normal-`,
  `-texture-transform-`), `--native-scene-transmission-probe`, `--native-scene-multisample-probe`,
  `--native-scene-raster-inspection-probe`, `--native-recording-probe`, `--native-viewport-probe`,
  `--native-viewport-visibility-probe`, `--native-viewport-lifecycle-probe`, `--native-viewport-device-removal-probe`,
  `--scene-inspection-gallery`, `--scene-camera-gallery`, `--scene-animation-gallery`, `--world-viewer-probe`.

Missing, and therefore R0 work before any gate can run: no World tab baseline exists for any game except FO76 (the
2026-08-28 accepted run: 44.58 fps average, 37.14 fps 1% low, 27.20 ms p99, 18.20 ms GPU frame, peak private
14.64 GiB; `docs/backlog/notes/2026-09-02-fo76-starfield-frame-budget.md`); the profiler records no load time and no
process private bytes or working set (load time is only derivable from JSONL timestamps and a log line,
`MainWindow.cs:903`); the 2D profiler has no percentiles. R0 adds `scene-load` events (data load start, cell grid
built, first presented frame, streaming quiescence) and process memory fields to the existing JSONL, moves the A/B
comparer into `tools/scripts/` with its exact-hash rule, and records the baselines below.

General rules: before and after runs on the same machine, same configuration, same pin, back to back and
alternating, under the owner's memory admission rule (2026-10-05: commit headroom at least 4 GiB plus 1 GiB physical;
the watchdog stops a run below 2 GiB headroom or 0.5 GiB physical, or above 8 GiB private bytes); clocks pinned for
captures; three runs per performance scenario; the baseline is the median of its runs and noise is the baseline's max
minus min. Every gate run writes a receipt (inputs, hashes, outputs) under `TestOutput/`. Heavy worlds exceed the
watchdog's private-bytes cap (FO76 peaked at 14.64 GiB), so the World tab gate needs an owner ruling on the cap for
profiler runs (decision Q14).

### 5.1 Gate A: BMT World tab loses nothing (before R1 to R4 land, and before S7)

Capture set: for each game BMT ships a World tab for (Morrowind, Oblivion, Fallout 3, New Vegas, Skyrim LE and SE,
Fallout 4, Fallout 76, Starfield, plus one DMP), three poses (an exterior with water and terrain, a dense settlement,
an interior) at three hours (noon, dusk, night), the four projections at one pose, and two motion runs
(`--capture-motion-orbit-degrees` and a forward run with `--capture-motion-live-frames`). The exact pose list is a
fixture file checked in with R1.

| Check | Threshold for R1 to R3 (pure moves) | Threshold for R4 (device and surface onto NativeViewport) and S7 |
|---|---|---|
| Offscreen captures | byte-identical PNGs | byte-identical; any differing pixel is fixed or stated and accepted by the owner |
| Shadow cascade hashes | identical | identical |
| Live-frame motion captures | byte-identical | byte-identical where the back-buffer format is unchanged |
| Streaming counters at quiescence (cells, references, submissions, lights, navmeshes) | identical | identical |
| Scripted picks and walk traces (profiler fixtures) | identical hits and poses | identical |
| Frame time p50 / p99 / 1% low | within noise, and at most +2% / +5% / -5% | same |
| Load time (data load to first quiescent presented frame) | at most +5% | at most +5% |
| Memory: private bytes, GPU local usage, descriptor and ring high-water | CPU at most +2%; GPU caps and high-water identical | same, plus no second device in the process |
| 2D top-down scenarios (`topdown-still`, `topdown-worldmap`, `topdown-interior`, `topdown-lighting`, `topdown-speedtree`) | byte-identical rasters, timings within the same limits | same |
| CLI sprite and NPC renders | byte-identical | byte-identical |

### 5.2 Gate B: NativeSceneView consumers keep or improve their behavior (R6)

| Check | Threshold |
|---|---|
| Every ControlGallery native probe (`--world-viewer-probe` 43 checks at `d9dab607`, `--scene-camera-gallery`, `--native-recording-probe`, the scene view, selection, raster inspection, transmission, multisample and animation probes, the 12-check viewport lifecycle and 7 device-removal checks) | same pass counts, no new skips, exit 0, empty stderr, zero graphics leases at closure, run on the commit before and the commit after |
| Pixel parity on a fixture corpus (the gallery fixtures, the AWE eight-game visual review set, NMT static DDM props) through `NativeSceneCapture` | byte-identical expected; otherwise at most 1 level per channel on at most 0.1% of pixels, stated per fixture; anything larger is a regression |
| Inspection and picking (`NativeSceneInspectionSnapshot` for scripted clicks, triangle and raster inspection results) | identical targets and evidence |
| Camera, walk and collision (scene camera gallery traces, `CreateGeometryCollisionProvider` queries) | identical poses and query results |
| Animation (animation gallery timelines, sampled poses) | identical samples |
| Thumbnails (`NativeSceneThumbnailIdentity`) | identical identities and bytes; if a renderer revision must enter the identity, caches invalidate once and the foundation agrees first |
| Performance (preparation time over the corpus, scene camera gallery frame time, memory high-water) | the gate A limits |
| Consumer acceptance | AWE Models and Levels tabs and NMT mesh converter and Models/Levels previews captured before and after at their pin bumps (run by the owning session) |

### 5.3 Gate C: world viewer and classic 3D (R7)

- `--world-viewer-probe` unchanged pass count.
- Classic capture set: Arena START.MIF and MAGE6.MIF, Daggerfall Privateer's Hold, B0000002.RDB and one RMB exterior,
  Battlespire L8 (the 7volc ring), Redguard ISLAND, the nine Shadowkey zones; same poses before (today's presenter with
  the interim units fix) and after. Geometry, orientation and depth must match (depth buffers compared within float
  tolerance; silhouettes identical); color differences are allowed only where the game's own shader replaces the
  neutral one, and each is stated per game with its engine evidence.
- Walk traces (Arena 60-unit eye), selection identities (`WorldSceneInstance.Id` round trip with the 2D map) and
  2D/3D focus transfer identical.
- The declared-versus-Unknown units test of section 3.2.

### 5.4 Gate D: the NIF scene viewer (R8)

Gate 1a hop captures (the 222-row regression) and NIF and NPC viewer captures byte-identical; animation and eye/skin
bindings identical; the scene viewer's budgets (64 MiB ring per frame, 16,384 persistent descriptors) absorbed by the
shared device without exceeding the World tab profile. Classic asset previews: the same classic capture set as gate C,
compared against today's assembler-based previews for geometry, orientation and depth; color differences only where the
per-game shader replaces the GLB bridge's material lowering, each stated.

## 6. Slicing plan (v2)

Each slice builds and tests on its own. Shared slices are Bethesda-owned branches from canonical main's tip, verified
(Full-analyzer builds at 0 errors with introduced warnings fixed, suites green except the base's known failures), then
integrated by Bethesda into canonical main per the 2026-10-08 ruling, with a mailbox claim before any edit and an
integration note after. Agents stage; the main session builds and tests. Each slice that adopts a mechanism from one
side for the other records, per capability row of section 2.2, the gate evidence that the choice lost nothing.

Order (Q6 decided: classic worlds right after the merged core; the existing consumers after the foundation agrees):

R0 -> R1 -> R2 -> R3 -> R5 -> R4 -> R7 -> R4W -> R6 -> R8 -> R9 -> R10 (R4W may run beside R7).

| Slice | Owner | Content | Size | Gates | Depends on |
|---|---|---|---|---|---|
| R0 | BMT (docs) | This design accepted; the foundation asked (section 4.5); open questions answered; baselines in both directions recorded (gate A per game, gate B probe receipts and capture corpus at `bd4c32ae`); the profiler's `scene-load` and process-memory fields; API listings of both surfaces | S | baselines recorded | none |
| R1 | BMT | In place, no behavior change, in cuts: (a) one frame body: `RenderFrameD3D12` (`Frame.cs:1047`) and `CaptureSceneCoreAsync` (`SceneCapture.cs:396-1328`) become one non-UI frame renderer in Core with modes (live, capture, top-down, export tile), and the top-down provider stops mutating live state; (b) `AtmosphereConstants` leaves `Frame.cs` as a Core type owned by the environment; (c) `RenderableSubmesh` splits into geometry and a `RenderMaterial` produced by the Bethesda material translator; (d) `ReferenceRenderer12` (7,934 lines with its partial) splits along its line map into collaborators; (e) the interfaces of section 2.7 introduced inside BMT with Bethesda implementations | L (five cuts) | A (byte-identical) | R0 |
| R2 | Shared claim G + BMT | New `Slfx77.Multitool.Rendering.Direct3D12`: `RenderDevice` (BMT creation code under Shared's lease and retirement contract, C1, C2, C27, C28), descriptor, ring, upload and deletion machinery, residency, arenas, texture cache core, the merged offscreen target and readback, tonemap mechanism, diagnostics. BMT's World tab, scene viewer and CLI move onto it. Shared's `Direct3D12Graphics` is not touched yet | L | A; CLI renders identical; gate B probes unchanged on the same commit | R1 |
| R3 | Shared claim H + BMT | The merged renderer with its world surface: instance renderer, mesh cache, pipelines and shader sets, batching, shadows, overlays, ray picking, collision queries, streaming scheduler, the frame body; plus the scene-side mechanisms the world surface adopts (leased two-phase input C5, state machine and presentation proof C4 and C11, explicit admission C6, the selection overlay C21). BMT's ESM chunk source produces the S1 `WorldSceneDocument` with decorators (Q9: accepted only if gate A's load-time and memory limits hold) | XL (two or three cuts) | A | R2 |
| R5 | Shared claim J | The scene surface on the merged renderer (`INativeSceneRenderer`): ModelDocument content (Shared's evaluator C8, decoders C10, the ModelDocument translator C15), the `neutral` shader set ported from `Scene.hlsl`, raster inspection C20, playback, capture state and thumbnails C25, visual collision C22, `RenderSpace` C7; the scene-side mechanisms of section 2.5 moved (or copied as donors, section 4.5); a new gallery route renders the gallery fixtures through it beside the current renderer (a probe, not a product toggle) | L | B measured (not switched) | R3 |
| R4 | Shared claim I | `WorldViewport3D` (S4.3) implementing `IWorldScenePresenter` on the merged renderer, with HUD shell, settings and frame diagnostics (S4.8), on a `RenderDevice` lease provider for `NativeViewport`. `Direct3D12Graphics` is unchanged until R6, so a window briefly holds two devices (the World tab and classic viewer on `RenderDevice`, `NativeSceneView` on the old one) | L | probe for the host; A where it applies | R3, R5, S4.2 |
| R7 | Shared claim L + BMT | Classic worlds on `WorldViewport3D` with per-game plug-ins (Arena, Daggerfall, Battlespire, Redguard, Shadowkey); `NativeWorldScenePresenter` is RE-HOSTED on the merged renderer with its API kept, because NMT's Levels consume it since NMT `17030f26` (foundation note, 2026-10-08); `WorldSceneModelComposer` and the cap retire only once no consumer uses them | L | C, plus NMT's Levels acceptance | R4, R5 |
| R4W | BMT | The World tab replaces its own device and swap chain with `WorldViewport3D` inside its existing tab | M | A including live frames | R4 |
| R6 | Shared claim K | After the foundation agrees: `Direct3D12Graphics` owns a `RenderDevice` (one device per window, Q2); `NativeSceneView`, `NativeScenePresenter`, `NativeSceneCapture` and the thumbnail producer run on the merged renderer; the retired internals go; gallery internals probes follow | M | B in full; A re-run (shared device) | R4, R5, foundation agreement |
| R8 | BMT | The scene viewer onto `NativeSceneView` on the merged renderer: NIF and NPC previews with the Bethesda preview plug-in (its second `GpuDevice12`, private texture cache and arena go away), classic asset previews (`ClassicLevelPreviewSource`, `ClassicMeshPreviewSource`) from the assembler and GLB bridge to the ModelDocument readers with the classic plug-ins, the Shadowkey preview and capture onto declared coordinates; retire `BethesdaViewerRenderSession12`, `BethesdaViewerStaticRenderer12` and the classic `XnGineViewerSceneAdapter` path | L | D | R6, R7 |
| R9 | BMT + Shared (S7) | World tab into `WorldViewerHost` (needs S3.6 to S3.15, S4.4, S4.5, S4.7) | XL | A and the 2D gates | R4W, the S3/S4 parity slices |
| R10 | BMT | Retire the legacy classic preview roles once their replacements pass (ledger rule): the orbit preview and the assembler-to-GLB-to-viewer bridge. `ArenaSceneAssembler` stays (the only voxel mesher; the `bmt.arena.mif` reader and `ArenaVoxelCollision` depend on it), `DaggerfallBlockSceneAssembler` stays as the RMB reader's placement oracle, and the CLI `classic` commands keep their assemblers until CLI replacements exist | M | C and D repeated | R7, R8 |

Claims (drafts; each a "Claim before any edit" bullet in the Bethesda section, whole-document publish after re-reading
the foundation section and its active claims):

- G `bethesda/render-core-device-v1`: NEW `src/Slfx77.Multitool.Rendering.Direct3D12/**` (project, `RenderDevice`,
  residency, arenas, texture cache core, merged offscreen target and readback, tonemap mechanism, diagnostics,
  NOTICE.md, LICENSE.BMT.txt), NEW `tests/Slfx77.Multitool.Rendering.Direct3D12.Tests/**`, ADDITIVE
  `Multitool.Shared.slnx`, `Directory.Packages.props` (only if a package is new), `docs/rendering-core.md`.
- H `bethesda/render-core-world-v1`: the same project's merged renderer and world-surface folders and tests; ADDITIVE
  `docs/rendering-core.md`.
- J `bethesda/render-core-scene-surface-v1`: the scene surface, ModelDocument content and the `neutral` set in the core;
  MOVE (with type forwards) or COPY (donor, if the foundation has not agreed) the section 2.5 scene-side files; NEW
  gallery route files; MODIFY `tools/Slfx77.Multitool.ControlGallery/App.xaml.cs` (one route).
- I `bethesda/render-core-world-host-v1`: NEW `src/Slfx77.Multitool.WinUI.Direct3D12/Worlds/WorldViewport3D.cs` with its
  HUD, status and settings types and a `RenderDevice` lease provider; ADDITIVE `src/Slfx77.Multitool.Core/Resources/en-US.json`
  (`WorldScene.*`), `docs/world-viewer.md`. No edit to `Direct3D12Graphics` or `Scenes/**`.
- L `bethesda/render-core-world-viewer-v1`: MODIFY `src/Slfx77.Multitool.WinUI.Direct3D12/Worlds/{NativeWorldScenePresenter,
  NativeWorldScenePresenterOptions}.cs` to host the merged renderer with their API kept (NMT's Levels consume them since NMT
  `17030f26`); DELETE `WorldSceneModelComposer.cs` and `src/Slfx77.Multitool.Core/Worlds/WorldSceneCompositionPlan.cs` only when no
  consumer remains (or keep the plan's filtering rules in the renderer's admission); MODIFY
  `tools/Slfx77.Multitool.ControlGallery/Worlds/**`, `docs/world-viewer.md`.
- K `bethesda/render-core-scene-view-v1` (after the foundation's written agreement and inside a freeze window): MODIFY
  `src/Slfx77.Multitool.WinUI.Direct3D12/Direct3D12Graphics.cs`, `Direct3D12Device.cs`, `Direct3D12GraphicsLease.cs`,
  `Direct3D12GraphicsProvider.cs`, `Scenes/**` (hosts over the merged renderer), DELETE the retired internals and
  `Scenes/Shaders/Scene.hlsl`, MODIFY the csproj, the gallery `Rendering/**` probes and
  `tests/Slfx77.Multitool.WinUI.Direct3D12.Tests/**`.

Risks (v2):

1. Size: about 52,000 BMT renderer lines plus 18,600 control lines, and about 21,800 lines of Shared's scene stack, move
   or reshape. Mitigated by R1 (reshape in place, byte-identical) and by moving in cuts.
2. Tests pinned to BMT paths: 150 BMT test files reference renderer types and about 135 source-contract test files read
   World tab or D3D12 sources (`SourceContract.AssertOrder` 509 uses, `Extract` 409, `ReadSource` 386, `ReadAppSource`
   289, `ReadShaderSource` 83). Shader pins keep working (the HLSL stays in BMT). C# pins move with their code into the
   Shared test projects or become behavior tests now that the code is portable.
3. Foundation concurrency: NMT adopted Shared native previews and thumbnails on 2026-10-08 and `04edf8e0` changed
   `Scenes/**` and `Worlds/**` the same day. R5's moves, R6 and R7's deletion need agreement or announcement (section
   4.5); the canonical checkout is live and dirty (`LICENSE.BMT.txt` deletion, lock files), so merges touch none of its
   dirty paths.
4. Staged device unification: from R4 to R6 a window holds two devices (the merged `RenderDevice` and the old one under
   `NativeSceneView`), still fewer than BMT's three today. R6 completes one device per window.
5. Merge choices can regress one side while helping the other (for example placeholders in previews, or leases slowing
   world loads). Each adoption is gated in both directions in the slice that makes it, and recorded per capability row.
6. Two surfaces on one object must stay coherent: one state machine, one snapshot, one inspection domain per loaded
   content. A test suite drives the same content through both surfaces and compares states and outputs.
7. Pixels for AWE and NMT: any change in shader code generation, resolve order or upload path shows in thumbnails and
   captures; the `neutral` set is a port with its root layout, not a re-derivation.
8. Hot-path indirection: interfaces only at feature and frame granularity; gate A's frame-time limits catch misses.
9. Licensing: BMT code is MIT, Shared is 0BSD AND MIT; every moved BMT file keeps the BMT permission notice; DDXConv
   stays in BMT; no GPL-derived code moves.
10. Shared conventions: XML documentation on every member, one type per file, sealed types, no partial outside generated
    WinRT types, the Full analyzer profile; BMT's 30 World tab partials and `NativeSceneController`'s 1,808 lines become
    collaborators. Trim safety: BMT's CLI is trimmed and reflection JSON throws there, so moved code stays
    reflection-free.
11. ESM input through `WorldSceneDocument` chunks adds one value-type array per loaded cell; Q9 makes gate A's load-time
    and memory limits the acceptance test.
12. Two descriptor-heap models: the scene side binds a heap per owner; the merged renderer binds one shader-visible
    CBV/SRV/UAV heap and one sampler heap per command list, so the `neutral` set's tables become ranges of them (R5).
13. Two root layouts (BMT's 13-slot world root; the `neutral` root of 56 DWORDs, two tables and s11): one root layout
    per shader set (`IRenderShaderSet.RootLayout`).
14. Environment-variable switches carry behavior today (indirect submission, static packets, front-to-back, small-prop
    LOD, HDR, shadow size, profiling); in Shared they become explicit options (Q13).
15. Latent behavior the gates will freeze: `TerrainRenderer12` uses `WorldGridConstants.CellSize` rather than the
    worldspace's cell size (inferred wrong for Morrowind's 8,192-unit cells). Byte-identical moves keep it; a fix is a
    separate, announced change with its own captures.

### 6.1 Decided (owner, 2026-10-08)

- Q1 to Q5, Q7, Q8, Q10 to Q13 and Q15 to Q18: accepted as recommended in 6.2 (~19:30).

- Q6: classic worlds first. R7 follows the merged core (R2, R3, R5, R4); R6 waits for the foundation's agreement.
- Q9: ESM world input through the shared `WorldSceneDocument` chunk contract with decorators, accepted only if gate A's
  load-time and memory limits hold.
- Q14: for profiler and baseline runs only, the private-bytes cap is each world's measured peak plus 25 percent,
  recorded in each receipt; the commit-headroom and physical floors stay.

### 6.2 Questions re-derived under the combination model: ALL ACCEPTED (owner, 2026-10-08 ~19:30)

The owner accepted every recommendation below as stated ("Accept all"), after the 17:15 answers rejected the v1
bundle and asked for the combination model. They are decided; the text is kept as the record of what was decided.

- Q1 Where the merged renderer lives. Both surfaces need it headless (BMT's CLI renders; `NativeSceneCapture` and the
  thumbnail producer have no reason to need WinUI), so it must be portable net10.0, and the scene surface's portable
  types (`NativeSceneInput`, `NativeSceneAppearance`, `NativeScenePreparationOptions`, `NativeSceneLimits`, the
  snapshot, state and inspection records, `NativeSceneCaptureRequest`, `NativeSceneCapture`) must live beside it.
  Options: (a) a new project `Slfx77.Multitool.Rendering.Direct3D12`, the moved types keeping their namespace with
  `[TypeForwardedTo]` from `Slfx77.Multitool.WinUI.Direct3D12` (source and binary compatible for AWE and NMT); (b)
  fold into the existing net10.0 `Slfx77.Multitool.WinUI.Direct3D12.Shaders` (no new reference, misleading name); (c)
  keep the types in the WinUI project and mirror them in the core (duplicate types and adapters). Recommended: (a).
- Q2 One device per window for both surfaces and every host, pools sized by BMT's adaptive rules (the World tab
  profile), each view charging its own `NativeSceneLimits`; reached in two steps (BMT's hosts from R4, R4W and R8;
  `NativeSceneView` consumers at R6). Recommended: yes.
- Q3 Adapter and fault policy: Shared's ownership, uncertain-retirement and device-removal semantics; BMT's DRED and
  feature-level probing; WARP as an explicit `RenderAdapterPolicy` (the World tab keeps PreferHardwareThenWarp, the
  default stays HardwareOnly). Q3b: transient frame failures retried up to three consecutive frames before `Faulted`, for
  every host. Recommended: as stated.
- Q4 Color pipeline per shader set: `neutral` stays LDR sRGB so AWE and NMT pixels do not change; the Bethesda sets stay
  HDR with their tonemaps; a scene-surface consumer reaches HDR by choosing a set that declares it; one MSAA selection
  rule (both sides already use 4x with a 1x fallback). Recommended: as stated.
- Q5 The API: both surfaces first-class on `NativeSceneRenderer`. `INativeSceneRenderer` is `NativeSceneView`'s API
  member for member (source compatible, additive extensions only: `Plugin`, `Streaming`, `Diagnostics`, world fields
  in `SceneCaptureState`); `IWorldSceneRenderer` is BMT's world API, adopting the scene side's leased two-phase input,
  states, admission, capture state and inspection domains. `NativeSceneView` and `WorldViewport3D` host it. The only
  deliberate break is the interim `NativeWorldScenePresenter` family. Recommended: as stated. Revised after acceptance
  (2026-10-08): NMT's Levels consume the presenter since NMT `17030f26`, so it is re-hosted with its API kept and no
  deliberate break remains.
- Q7 Classic shader sets: separate files per game from day one, Assumed where no engine trace exists, in the permutation
  inventory, with routes admitted explicitly (C6). For BMT's existing fail-soft `GameShaderPair`: keep its fallback but
  report every fallback through the diagnostic channel, so nothing degrades silently and no Bethesda output changes.
  Recommended: as stated.
- Q8 Palettes: live rendering samples indices, palette and light tables in the per-game shader (engine-faithful); the
  decoded-RGBA path (Shared's admission of the indexed PNG standard payload) stays for the `neutral` set and for
  exports; the merged texture source carries both forms. Recommended: as stated.
- Q10 Gate thresholds, now in both directions: byte-identical for pure moves; p50 +2%, p99 +5%, 1% low -5%, load time
  +5%, CPU memory +2%, GPU caps identical; gate B probe pass counts unchanged with no new skips; at most 1 level on 0.1
  percent of pixels for AWE and NMT fixtures where byte identity is impossible, stated per fixture. Every capability
  adoption is measured in the slice that makes it, in both suites. Recommended: as stated.
- Q11 Ownership: Bethesda claims, builds, integrates and announces (2026-10-08 ruling); the foundation's agreement is
  required before R5 moves `Scenes/**` mechanisms (else donor copies until R6) and for R6; R7's deletion of
  `NativeWorldScenePresenter` is announced in its claim. Ask at R0. Recommended: as stated. Revised after acceptance
  (2026-10-08): R7 re-hosts the presenter instead of deleting it (NMT consumes it), announced in claim L.
- Q12 Scope: BMT's scene viewer (NIF, NPC and classic asset previews, R8) is in the program. Recommended: yes.
- Q13 Environment-variable switches become explicit `NativeSceneRendererOptions` with BMT's current defaults, validated
  at construction (Shared's rule), with no environment reads inside Shared; each off-by-default path (indirect
  submission, static packets, front-to-back, small-prop LOD) is decided before R3: default on after its own gate A run,
  or deleted. Recommended: as stated.
- Q15 (new) Completeness versus streaming: live views draw placeholders while meshes and textures stream and report
  `Prepared`; `Presented`, `CaptureFrame`, captures and thumbnails require the requested set resident and quiescent.
  BMT's live view keeps its look; its snapshot reports `Prepared` while streaming. Recommended: as stated.
- Q16 (new) Picking: both mechanisms on both surfaces; worlds default to ray picking (element identities, no readback),
  documents default to raster inspection (exact, alpha aware). Recommended: as stated.
- Q17 (new) Cache scope: mesh, texture and pipeline caches per device, shared by every view and keyed by source identity
  plus content key, with per-view charging against `NativeSceneLimits` and residency pins per view so one view cannot
  evict what another is drawing. Recommended: as stated.
- Q18 (new) `SceneCaptureState` for worlds: optional fields (entry id, hour, day, weather, draw distance) and a schema
  version, so a world view is reproducible from the GUI like a scene view; existing states parse unchanged.
  Recommended: as stated.

## 7. Open evidence items (R0) (v2)

### 7.0 R0 evidence recorded (2026-10-09) and the corrections it makes

Read-only evidence at BMT `6b638f1b`, Shared `bd4c32ae`, AWE `01ad8c66`, NMT `e87a6610`, under BMT
`TestOutput/renderer-r0-20261009/` (`api-scene-surface.txt`, `api-world-surface.txt`, `consumers.md`,
`worldviewdata-mapping.md`, `classification-confirmation.md`, `receipt-template.md`). Items 2 to 5 of the list below are
done by it; items 1 and 6 remain (baselines need an owner-away window; the foundation's answers are pending since the
2026-10-09 mailbox note).

- Scene surface: 319 types and 2,367 public members (Direct3D12 36 / 309, WinUI 30 / 271, the Core closure 253 / 1,787).
  World surface: 35 BMT types and 939 members, each mapped to a section 2.7 interface (408 of the control's 741 members
  and the 73 non-private members of `ReferenceRenderer12`). Consumers: 53 files (BMT 20, AWE 26, NMT 7) use 145 members
  of 55 tracked types; section 4.4's AWE list misses about 14 of those files.
- NMT uses `NativeWorldScenePresenter` in one file (`NativeLevelPreview.cs`: the constructor and 12 members), never
  `NativeWorldScenePresenterOptions`; `WorldSceneModelComposer` is internal. R7 keeps those 13 members source compatible.
- Corrected classifications: `ReferenceRenderer12` is at least 50.8 percent generic (estimated 40), Bethesda-specific 36
  to 40 percent; `ReferenceMeshCache12` at least 65.1 percent generic (estimated 50); `GpuMeshUploader`,
  `OpaqueBatchRegistry12` and `StaticOpaquePacketPolicy` move from G to GP; the 13 infrastructure files of section 1.2
  are confirmed G. The terrain cell-size risk (risk 15) is confirmed in `TerrainRenderer12.cs` (658, 925-932, 962,
  1269-1271); its visual effect is unmeasured.
- WorldViewData: the 58 members are confirmed (288 references): 15 reach S1 fields, 39 are plug-in inputs (17 of them
  environment), 4 are host-side. The S1 contract has no per-instance variant field, so MODS/MSWP/MODC variants fold into
  the `ModelKey` string unless S1 gains one (decide in R3).

First gate A run, New Vegas (2026-10-09, `TestOutput/renderer-r0-baselines-20261009/receipts/fnv.receipt.json`; the
profiler's new scene-load and memory fields worked on every run). Live exterior, three runs: fps median 59.98 (noise
0.12), 1% low 47.4 fps (noise 6.4), p99 20.5 ms (noise 7.1), data load to streaming quiescence 89.0 s (noise 29.1 s,
64 to 93 s), peak private bytes median 3.62 GB. Four findings for the gates:

- The frame rate is vsync-pinned (60 Hz), so p50 frame time cannot discriminate a renderer change; gate A needs an
  uncapped presentation mode for its frame-time rows (or must drop p50 and rely on p99, 1% low and GPU time).
- Load-time noise is about a third of the median, so the +5% load-time limit is unmeasurable as specified; it needs
  more runs, a warm-cache protocol, or a limit stated against the measured noise.
- The runner first derived the private-bytes cap from the first completed run only (3.37 GiB x 1.25 = 4.21 GiB) and
  stopped the game when the forward-motion capture reached 4.26 GiB; it now follows Q14 as written, the running maximum
  of every completed run's measured peak x 1.25 (here 3.95 GiB, so 4.94 GiB).
- Live-settlement runs 1 and 2 overlapped a Shared build in another checkout (the build-slot lease serializes one
  checkout, not the machine), so their frame times are contaminated; baselines must run with nothing else on the machine
  and are repeated as `fnv.quiet-1`.

Corrections to the design (within the owner's decisions):

1. `RenderAdapterPolicy` (section 2.7) keeps a `WarpOnly` member: BMT's GPU tests use it in 6 places (Q3's defaults are
   unchanged).
2. Section 4.2 listed four INTERNAL types as kept public surface (`NativeSceneThumbnailIdentity`,
   `NativeSceneCapturePixels`, `NativeSceneMapCoordinator`, `NativeSceneSelectionControls`): they are internal and stay
   internal; the public listing is the R0 file.
3. Q1's moved types include the UI-free `Slfx77.Multitool.WinUI.Rendering` seam types (BMT implements four of their
   interfaces) and the `Direct3D12Device.Present(Direct3D12Surface)` split (line 357); with that move 78 of 112 scene-side
   files become portable (61 today).
4. New R2/R5 work item: `SceneTexturePixels` decodes 8-bit PNG through WinRT `BitmapDecoder` (line 327), so the
   headless capture and thumbnail path needs a managed 8-bit PNG decoder with byte-identical output before the core is
   portable (Shared has none for 8-bit); gate B's thumbnail identities pin it.
5. R7 also depends on: the world-viewer probe's reads of `CanWalk`, `CompositionStates`, `MissingModelCount` and
   `PlacementCount` (composer-path members R7 retires: the probe moves to the re-hosted presenter's equivalents), a BMT
   source-contract test pinning `new NativeWorldScenePresenter(` in `ClassicWorldMapPane.cs` (replaced in R7), and NMT's
   presenter documents declared `SceneUnits.Unknown` (gate C adds an NMT placed-DDM level).
6. Counts: the control declares 40 `Profiler_*` members (the profiler calls 37 at `6b638f1b`, 38 after the 2026-10-09
   load and memory fields); `Game` has 68 references; the "about 112 identifiers" figure is 82 distinct game-named
   identifiers.

Settled by the v1 pass and still valid: the reference renderer's API and line map (1.2.1), the frame order (1.6), the
58 `WorldViewData` members, the root signatures of both renderers, the probe routes, Shared's public scene surface
(4.2), what the classic adapters and readers produce (3.0), and that the scene viewer bridges classic content from GLB
rather than from ModelDocument (so `ModelDocumentMeshSource` is new code in R5).

Corrected in v2: v1's item 5 asked where the interim `SceneUnits.Unknown` composition lived. It never landed: it was a
local diagnostic edit, reverted the same hour, and the foundation's `04edf8e0` (now on canonical main `bd4c32ae`) is
the fix. BMT's pin moves to `bd4c32ae` in a landing now running, so v1's note about the submodule worktree differing
from the pin is resolved by that landing.

R0 must still record, before R1 starts:

1. Baselines in both directions: gate A per game (only FO76 numbers exist) with the new `scene-load` and process-memory
   JSONL fields and the A/B comparer moved into `tools/scripts/`; gate B receipts of every ControlGallery native probe
   and the AWE and NMT capture corpus at `bd4c32ae`.
2. Checked-in API listings of both surfaces: `Slfx77.Multitool.WinUI.Direct3D12` and the `Slfx77.Multitool.WinUI`
   rendering types (scene surface), and the BMT renderer members that become the world surface.
3. The 58 `WorldViewData` members mapped onto the S1 contract or a plug-in input.
4. Per-file confirmation of every classification marked (inferred), in particular the generic share of
   `ReferenceRenderer12` (estimated at 40 percent) and `ReferenceMeshCache12` (estimated at 50 percent), and the
   portability of each scene-side file listed in section 2.5 (which parts are WinUI-bound).
5. A receipt template with one row per capability of section 2.2, filled by the slice that adopts the mechanism.
6. Done: the foundation's answers are in section 4.6 (2026-10-09); the owner's answers to Q1 to Q5, Q7, Q8, Q10 to Q13
   and Q15 to Q18 are in (2026-10-08: all accepted as recommended).
