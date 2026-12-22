using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.WorldData.Water;

namespace BethesdaMultitool;

public sealed partial class WorldView3DControl
{
    private float? _topDownInteriorCeilingZ;

    // The overlay's own scene depth for its water pass (sweep item R2): slot, view and read-only-DSV hand-over.
    private readonly TopDownWaterDepth _topDownWaterDepth = new();

    private const string TopDownWaterNeedsGroundDepthReason =
        "Water not drawn at this zoom: the overlay draws ground depth from 24 render pixels per cell, and the " +
        "water is shaded by the depth of the ground beneath it.";

    private const string TopDownLavaNotDrawnReason = "Lava not drawn: its look is not read from the game.";
    private const int InteractiveTopDownMaxMeshUploadsPerPass = 128;

    // Interior top-down overlay state: the interior currently loaded for the overlay + its converged
    // ceiling-clip world Z (the height below which the floor plan shows; null until the scene's mesh
    // bounds have streamed in enough to compute it). Reset when the interior changes / on exterior.
    private uint? _topDownInteriorFormId;
    // Explicit interface implementation: the interface + TopDownRender are internal, so these can't
    // be public members on this public control (CS0050). The 2D map only ever calls them via the
    // ITopDownSceneRenderer reference it's handed, so explicit implementation is exactly right.

    private bool CanRenderTopDownCore =>
        _gpu12 is not null && _commandRecorder12 is not null &&
        _ringBuffer12 is not null && _cbvSrvUavHeap12 is not null &&
        _rootSignature12 is not null && _deletionQueue12 is not null &&
        _terrain is not null && _references is not null;

    /// <inheritdoc />
    bool ITopDownSceneRenderer.CanRenderTopDown => CanRenderTopDownCore;

    private EventHandler? _canRenderTopDownChanged;

    /// <inheritdoc />
    event EventHandler? ITopDownSceneRenderer.CanRenderTopDownChanged
    {
        add => _canRenderTopDownChanged += value;
        remove => _canRenderTopDownChanged -= value;
    }

    private void RaiseCanRenderTopDownChanged() => _canRenderTopDownChanged?.Invoke(this, EventArgs.Empty);

    /// <inheritdoc />
    async Task<TopDownRender?> ITopDownSceneRenderer.RenderTopDownAsync(
        float worldMinX, float worldMaxX, float worldMinY, float worldMaxY,
        int pixelWidth, int pixelHeight, bool showDisabled, bool showWater, uint? worldspaceFormId,
        IReadOnlyCollection<PlacedObjectCategory> hiddenCategories,
        bool enableLighting, float gameHour, uint? interiorCellFormId, bool includeTerrainColor,
        TopDownProjection projection, (float Min, float Max)? contentWorldZ,
        float trimetricYawDegrees, CancellationToken ct, bool interactiveOverlay, WeatherRecord? mapWeather)
    {
        if (!CanRenderTopDownCore) return null;
        if (worldMaxX <= worldMinX || worldMaxY <= worldMinY) return null;
        if (pixelWidth <= 0 || pixelHeight <= 0) return null;
        ct.ThrowIfCancellationRequested();
        if (InheritedStateTrace.IsEnabled)
        {
            TraceInheritedState(InheritedStateTracePass.TopDown, InheritedStateTracePhase.Enter);
        }

        // Sync the 3D control's active view to what the 2D map is showing (the 3D view picks its own
        // initial view independently). Switching reloads the renderers' cells, so the overlay matches
        // the map instead of a stale view. No-op when already current. Interior cells take the
        // single-cell path + a ceiling clip (the roof is removed so the floor plan shows); exteriors
        // render the whole worldspace as before.
        float? ceilingClipZ = null;
        if (interiorCellFormId is uint interiorId)
        {
            if (!EnsureActiveInteriorCell(interiorId)) return null;
            if (_topDownInteriorFormId != interiorId)
            {
                _topDownInteriorFormId = interiorId;
                _topDownInteriorCeilingZ = null; // converge afresh for the new interior
            }

            // First render has no resident mesh bounds yet → no clip (roof shows briefly); the
            // post-render pass below computes the real ceiling and re-requests until it converges.
            ceilingClipZ = _topDownInteriorCeilingZ;
        }
        else
        {
            if (!EnsureActiveExteriorWorldspace(worldspaceFormId)) return null;
            _topDownInteriorFormId = null;
            _topDownInteriorCeilingZ = null;
        }

        // Everything this pass reads from the control's fields and XAML, read once right after the world
        // sync above, which can change the selected world, the cell size and the camera near plane (R1 C1).
        var topDownInputs = ReadTopDownFrameInputs();

        var finalW = Math.Clamp(pixelWidth, 1, topDownInputs.MaxFinalDimension);
        var finalH = Math.Clamp(pixelHeight, 1, topDownInputs.MaxFinalDimension);
        // When scene MSAA is active the offscreen target is multisampled (GpuOffscreenSceneTarget12
        // reads GpuDevice12.SceneSampleCount), so MSAA provides the edge AA and we skip the
        // supersample multiply — keeping the target memory-neutral (4x MSAA at NxN == 1 sample at
        // 2Nx2N) and the terrain/reference PSOs (SampleDesc = SceneSampleCount) matching the target.
        var supersample = _gpu12!.SceneSampleCount > 1 ||
                          Math.Max(finalW, finalH) >= SupersampleDropDimension
            ? 1
            : TopDownSupersample;
        var ssWidth = finalW * supersample;
        var ssHeight = finalH * supersample;

        // Orthographic viewProj + covering cylinder. Straight-down keeps the world-axis-aligned
        // contract (see TopDownViewProjBuilder — east→right, north→top, no readback flip); trimetric
        // tilts the camera and frames in view space. The renderers treat viewProj as an opaque
        // matrix, so both bypass the perspective CameraState.
        //
        // billboardRight/Up are the camera axes SpeedTree leaf cards must face. Straight-down uses
        // world X/Y (leaves laid flat in the ground plane, else canopies are edge-on and vanish);
        // trimetric uses its own basis for the same reason.
        Matrix4x4 viewProj;
        VisibilityCylinder cylinder;
        System.Numerics.Vector3 billboardRight, billboardUp, sceneCameraForward;
        // The orthographic near/far the water reads its depth back with (the ceiling clip moves near).
        (float ZNear, float ZFar) depthRange;
        if (projection == TopDownProjection.Trimetric)
        {
            var (contentMinZ, contentMaxZ) = contentWorldZ ?? (0f, 0f);
            // NO ceiling clip under a tilted camera. The clip is implemented by pulling in the NEAR
            // PLANE, which is perpendicular to the view axis — that is a horizontal slice only when
            // the camera looks straight down. Tilted, it cuts diagonally through the scene and
            // shears off whatever is nearest the camera: near-side walls, floor edges and props all
            // came back sliced flat.
            //
            // It is also unnecessary. Interior shells are modelled with inward-facing normals, so
            // viewed from outside the roof is back-facing and the rasterizer culls it — the room is
            // visible without removing anything.
            var tri = TrimetricViewProjBuilder.Build(
                worldMinX, worldMaxX, worldMinY, worldMaxY, contentMinZ, contentMaxZ,
                clipWorldZMax: null, yawDegrees: trimetricYawDegrees);
            viewProj = tri.ViewProj;
            cylinder = TrimetricViewProjBuilder.BuildCoverCylinder(
                worldMinX, worldMaxX, worldMinY, worldMaxY, topDownInputs.CellSize);
            billboardRight = tri.Right;
            billboardUp = tri.Up;
            sceneCameraForward = tri.Forward;
            depthRange = (tri.ZNear, tri.ZFar);
        }
        else
        {
            viewProj = TopDownViewProjBuilder.BuildViewProj(
                worldMinX, worldMaxX, worldMinY, worldMaxY, ceilingClipZ);
            cylinder = TopDownViewProjBuilder.BuildCoverCylinder(
                worldMinX, worldMaxX, worldMinY, worldMaxY, topDownInputs.CellSize);
            billboardRight = System.Numerics.Vector3.UnitX;
            billboardUp = System.Numerics.Vector3.UnitY;
            sceneCameraForward = -System.Numerics.Vector3.UnitZ;
            depthRange = TopDownViewProjBuilder.DepthRange(ceilingClipZ);
        }

        // Reuse the offscreen target across requests; recreate only when the supersampled size
        // changes. Avoids per-request allocation of two committed textures + RTV/DSV heaps + a
        // readback buffer (steady allocator/GPU churn that compounded the overlay-on slowdown).
        GpuOffscreenSceneTarget12 target;
        try
        {
            if (_topDownTarget is null || _topDownTargetW != ssWidth || _topDownTargetH != ssHeight)
            {
                _topDownTarget?.Dispose();
                _topDownTarget = new GpuOffscreenSceneTarget12(_gpu12!, ssWidth, ssHeight);
                _topDownTargetW = ssWidth;
                _topDownTargetH = ssHeight;
            }

            target = _topDownTarget;
        }
        catch (Exception ex)
        {
            Log.Warn("WorldView3DControl: top-down target alloc failed: {0}", ex.Message);
            _topDownTarget = null;
            _topDownTargetW = _topDownTargetH = 0;
            return null;
        }

        // === Terrain depth pre-pass scope gate ===
        // The pre-pass exists so placed references depth-test against the ground (partially buried
        // meshes get clipped); it writes NO colour — the 2D map draws its own terrain layer beneath.
        // Its cell set is the CULL CYLINDER, which at whole-worldspace zoom is the entire worldspace:
        // measured on WastelandNV zoom-to-fit, terrainVisible=16,395 cells every pass, admitted for
        // full-detail build (33x33 grid + 4-layer blend weights + textures, ~150 KB of GPU geometry
        // each) at a hard 16 cells/pass — 583 passes reached only 9,312 cells, i.e. ~6.3 minutes and
        // ~2.4 GB of geometry to finish. Worse, `NewUploads` stays non-zero for that whole time, so
        // StreamingQuiescence never reports quiesced and the overlay re-renders the FULL scene
        // (1.29 M-candidate cull + ~41 k submesh draws + readback, ~371 ms) on a loop indefinitely.
        //
        // At that zoom one CELL covers ~16 screen px, so the ground silhouette a 33x33 mesh resolves
        // is far below what the readback can show, and every reference on it is sub-pixel. Gate the
        // pre-pass on the SAME projected-cell-size threshold the 2D map already uses to swap its own
        // terrain layer to the aggregate LOD bitmap (TerrainAggregateScreenPxThreshold = 24 px/cell),
        // so the two agree about when the view is an overview rather than a per-cell view.
        // TRADE-OFF (visible, deliberate): below the threshold references are no longer occluded by
        // terrain, so geometry authored beneath the surface (vault/cave shells, foundation blocks)
        // can show as specks. Interiors always keep the pre-pass — their ceiling clip is what makes
        // the floor plan readable, and a single interior cell is never an overview.
        //
        // includeTerrainColor overrides the gate entirely: the gate's premise is that a terrain
        // layer already exists underneath this render, which is false for a standalone capture.
        var worldUnitsPerPixel = (worldMaxX - worldMinX) / MathF.Max(ssWidth, 1);
        var pixelsPerCell = topDownInputs.CellSize / MathF.Max(worldUnitsPerPixel, 1e-6f);
        var terrainDepthEnabled = includeTerrainColor
                                  || interiorCellFormId is not null
                                  || pixelsPerCell >= TopDownTerrainDepthMinPixelsPerCell;

        // Water is drawn only where the game's water is read (owner decision of December 2: Fallout 4,
        // Fallout 76 and Starfield draw none in the 2D map until it is) and only over ground depth this pass
        // draws: each game's shader shades by the water column it reads from that depth, and with no ground
        // depth (the overview gate above) the plane would cover dry land as bottomless water.
        var waterGame = _data?.Game ?? Core.Games.BethesdaGame.Unknown;
        // A lava WATR is not drawn either: its look (the shaders' lava branch) is BMT's, not read, as the 2D water
        // refuses it (MapWaterLook).
        var waterNotDrawnReason = !showWater || _water is null ? null
            : ZenithWater.NotReadReason(waterGame)
              ?? (WaterAppearance.FromWaterRecord(_waterAppearanceSelection.Water)?.IsLava == true
                  ? TopDownLavaNotDrawnReason
                  : null)
              ?? (terrainDepthEnabled ? null : TopDownWaterNeedsGroundDepthReason);
        var drawWater = showWater && _water is not null && waterNotDrawnReason is null;
        var waterDepthIndex = NoDepthSrv;
        if (drawWater)
        {
            _topDownWaterDepth.Reserve(_cbvSrvUavHeap12!); // early with the 3D surface (Lifecycle.cs); else here
        }

        var waterDepthReady = drawWater && _topDownWaterDepth.TryPrepare(_gpu12!, target, out waterDepthIndex);

        ulong fenceValue;
        bool isComplete;
        bool isFullySettled;
        int groundCellsPending;
        var prevShowDisabled = _references!.ShowInitiallyDisabled;
        var prevRefThrottled = _references.StreamingThrottled;
        var prevTerrainThrottled = _terrain!.StreamingThrottled;
        try
        {
            _references.ShowInitiallyDisabled = showDisabled;
            // Apply the 2D map's category filter for this overlay render so the rendered meshes match
            // the map's legend toggles (restored to the 3D view's own set in the finally block).
            _references.SetHiddenCategories(hiddenCategories);
            // Let on-demand passes use the full decoding queue. The interactive overlay still caps the
            // mesh uploads it submits in one pass so a large ready backlog cannot monopolize the UI.
            _references.StreamingThrottled = false;
            _terrain.StreamingThrottled = false;
            UpdateTextureMemoryAdmission(exactPass: true);
            var recorder = _commandRecorder12!;
            recorder.BeginFrame();
            try
            {
                var cmd = recorder.CommandList;
                _deletionQueue12!.Tick();
                // Sampled here too, not just in the live loop: this path turns streaming throttling
                // OFF to fill cells in bulk, so it is where residency climbs fastest and where a
                // signal that stopped updating would be most misleading.
                _gpu12!.VideoMemory.Tick();
                _ringBuffer12!.ResetFrame(recorder.FrameIndex);
                _cbvSrvUavHeap12!.BeginFrame(recorder.FrameIndex);
                _gpu12!.PumpDebugMessages();

                // SetDescriptorHeaps before SetGraphicsRootSignature (bindless ordering), mirroring
                // RenderFrameD3D12.
                cmd.SetDescriptorHeaps(1, new[] { _cbvSrvUavHeap12.Heap });
                cmd.SetGraphicsRootSignature(_rootSignature12!.RootSignature);

                // b3 for the overlay's references and water. Fog OFF (the 2D map has no fog control).
                // Lighting is the map's (owner decision of December 2): on by default, each game's sun and
                // ambient from its weather at the map's hour; off is the map's labelled flat-shade
                // diagnostic. This view's Lighting and Sky toggles do not apply (followViewToggles: false).
                // No shadows: the overlay records no shadow pass, so the live view's map would be stale.
                // The readback and b3 take the plain clamp, as the map's ground does (MapGroundLight runs no image
                // space): no weather tint, no sunlight, grass or emissive dimmer. Near miss (owner report of
                // December 18): the game's image space, which drew New Vegas's meshes orange over a neutral ground,
                // Lighting off included.
                var tonemap = GpuTonemapSettings.ClampDefaults;
                target.TonemapSettings = tonemap;
                BindAtmosphereConstants(cmd, recorder.FrameIndex, topDownInputs.World, enableFog: false,
                    enableLighting: enableLighting, gameHourOverride: gameHour, weatherOverride: mapWeather,
                    enableShadows: false,
                    shadingCameraPosOverride: cylinder.Position,
                    lightVisibility: cylinder, tonemapOverride: tonemap,
                    lightViewProjection: viewProj,
                    lightViewportWidth: target.Width,
                    lightViewportHeight: target.Height,
                    followViewToggles: false);

                target.Bind(cmd);
                if (terrainDepthEnabled)
                {
                    if (includeTerrainColor)
                    {
                        _terrain!.Render(viewProj, cylinder); // colour + depth: self-contained image
                    }
                    else
                    {
                        _terrain!.RenderDepthOnly(viewProj, cylinder); // depth pre-pass: ground occludes refs
                    }
                }

                // SpeedTree leaf cards re-face the billboard basis; the live frame sets it from the
                // perspective camera, but this ortho capture looks straight down (east→+X right,
                // north→+Y up per TopDownViewProjBuilder). Lay the leaf cards flat in the ground plane
                // so foliage is visible from above instead of edge-on (otherwise SPT canopies vanish in
                // the overlay). Pin wind strength/time for a clean deterministic pose. In FNV,
                // weather strength zero intentionally retains GRASS2000's five-unit minimum bend;
                // only the Animations switch requests the undeformed rest pose.
                _references.SetLeafBillboardBasis(billboardRight, billboardUp);
                // MUST be the CAPTURE seam, never SetWind: the leaf basis above is re-supplied by the
                // live frame every tick, but the wind rig INTEGRATES history — SetWind(dir, 0, 0) writes
                // the live rig's lastTime = 0 and foldStrength = 0, so the next live frame's
                // `_matrixTimes *= foldStrength / S` zeroes all four oscillator clocks. Every canopy
                // group then restarts at phase 0 (yaw 0, pitch 0.61·S — the cos extreme) in unison, and
                // this overlay re-renders on a loop while streaming converges, so the reset repeats: the
                // 2026-08-11 "SPT trees sway too strongly again" report. The capture rig is per-render
                // state the live frame's SetWind clears, so a one-shot render cannot perturb live sway.
                _references.SetWindForCapture(WindDirection, 0f, 0f);
                // The legacy split, as the 3D export renders it: blended submeshes wait until after the
                // water (below-water ones before it), so water never paints over them. The routing flag is
                // per-frame state on the SHARED renderer, reset here rather than inherited from the last
                // live frame; blends keep the hardware depth test, never a live frame's depth SRV.
                _references.SetTransparencyStreamActive(false);
                _references.SetSceneDepth(NoDepthSrv, topDownInputs.CameraNearPlane, _camera.FarPlane);
                _references.Render(
                    viewProj,
                    cylinder,
                    deferBlended: true,
                    cameraPosition: cylinder.Position,
                    cameraForward: sceneCameraForward,
                    maxMeshUploads: interactiveOverlay ? InteractiveTopDownMaxMeshUploadsPerPass : int.MaxValue);
                var waterPartitioned = false;
                if (drawWater && _water is not null)
                {
                    // Height-correct water for the overlay: the offscreen DSV holds the terrain + reference
                    // depth, so the depth-tested water lets the ortho-topmost surface win (docks and bridges
                    // above the plane show, submerged geometry is covered), and the same depth, read through
                    // the overlay's own slot, gives each game's shader the real water column under every
                    // pixel (its depth branch, not the no-depth proxy). The map suppresses its own water
                    // layer wherever this overlay draws.
                    _water.SetNifWaterPlanes(_references.NifWaterPlanes);
                    if (_water.HasVisibleWaterToPartition(cylinder))
                    {
                        _references.RenderBlendedDeferredBelowWater(_water, cylinder.Position.Z);
                        waterPartitioned = true;
                    }

                    if (waterDepthReady && _topDownWaterDepth.TryBeginWaterPass(cmd, target))
                    {
                        _water.SetOrthographicSceneDepth(waterDepthIndex, depthRange.ZNear, depthRange.ZFar,
                            _topDownWaterDepth.SampleCount, sceneCameraForward);
                    }
                    else
                    {
                        _water.SetSceneDepth(NoDepthSrv, topDownInputs.CameraNearPlane, _camera.FarPlane);
                    }

                    // Clear the LIVE window's planar sky-reflection binding, as SceneCapture does: it is a
                    // SCREEN-SPACE lookup (SampleSkyReflection divides SV_Position by the live frame's
                    // dimensions, which persist on the renderer), so left bound the overlay sampled the
                    // live window's mirrored sky stretched across the map. No mirrored target of our own:
                    // a planar mirror under a parallel top-down view reflects the zenith at every pixel.
                    // The gradient fallback, with the view straight down at every pixel (the orthographic
                    // lane), is the sky's zenith at the map's hour perturbed by the ripple normal (owner
                    // decision of December 2), as little as a ripple shifts the live view's mirrored sky
                    // (water_common.hlsli, SampleSkyReflection). No restore is needed:
                    // the live frame re-supplies the binding every frame.
                    _water.SetWaterReflection(null, 0, 0);
                    // The clouds of the map's weather, laid as the map's own water lays them (MapWaterClouds).
                    BindMirroredClouds(topDownInputs.World, mapWeather, gameHour);
                    // Pin the water clock: the 2D map is a STATIC view of the world (user ruling
                    // 2026-08-10), and the overlay re-renders while streaming converges — a live
                    // clock re-phases the noise scroll, shader time, and the legacy water00..31
                    // frame on every pass. t=0 matches the SetWindForCapture(dir, 0, 0) pose pin above and
                    // makes settled overlay renders pixel-stable. No restore needed: the live frame
                    // renders through the null-time overloads, which fall back to the live clock.
                    _water.RenderAtTime(viewProj, cylinder, default, 0f, isPerspectiveProjection: false);
                    _topDownWaterDepth.EndWaterPass(cmd, target);
                    // Back to the perspective lane and no depth, as the live frame expects to find it.
                    _water.SetSceneDepth(NoDepthSrv, topDownInputs.CameraNearPlane, _camera.FarPlane);
                }

                if (waterPartitioned && _water is not null)
                {
                    _references.RenderBlendedDeferredAtOrAboveWater(_water, cylinder.Position.Z);
                }
                else
                {
                    _references.RenderBlendedDeferred();
                }

                if (InheritedStateTrace.IsEnabled)
                {
                    TraceInheritedState(InheritedStateTracePass.TopDown, InheritedStateTracePhase.Exit);
                }

                _topDownWaterDepth.Restore(cmd, target);
                target.RecordReadback(recorder);
            }
            finally
            {
                try
                {
                    // A pass that failed after the depth hand-over still submits a self-consistent list,
                    // as the scene capture's failure path does; after a completed pass this records nothing.
                    _topDownWaterDepth.Restore(recorder.CommandList, target);
                }
                finally
                {
                    recorder.EndFrame();
                }
            }

            fenceValue = recorder.LastSubmittedFenceValue;

            // Interior ceiling clip: now that this render populated the survivor set + their mesh
            // bounds, compute the scene's real geometric ceiling and clip just below it (the roof slab
            // is thin relative to room height, so a small margin off the top removes it while keeping
            // walls/furniture). If the clip changed materially from what THIS render used, request one
            // more pass so the displayed overlay is the clipped one. Converges in 1–2 extra renders as
            // meshes stream in; exteriors never set a clip.
            // Trimetric takes no ceiling clip (see the projection branch above), so it must not run
            // the clip's convergence loop either — that would spend extra passes computing a value
            // nothing consumes and hold IsComplete false while doing it.
            var ceilingNeedsAnotherPass = false;
            if (interiorCellFormId is not null &&
                projection != TopDownProjection.Trimetric &&
                _references!.GetRenderedSceneWorldZExtent() is { } zext)
            {
                var span = MathF.Max(zext.Max - zext.Min, 0f);
                var margin = Math.Clamp(span * 0.05f, 64f, 512f);
                var clip = zext.Max - margin;
                if (_topDownInteriorCeilingZ is not float prev || MathF.Abs(prev - clip) > 16f)
                {
                    _topDownInteriorCeilingZ = clip;
                    ceilingNeedsAnotherPass = true;
                }
            }

            // Terrain only participates in convergence when this pass actually rendered it. When the
            // scope gate skipped the pre-pass, _terrain.LastStats is whatever the last call left
            // behind (RenderInternal resets it on entry, so nothing clears it while skipped) — reading
            // it would pin the overlay incomplete on a stale non-zero NewUploads forever.
            var terrainStatsForQuiescence = terrainDepthEnabled ? _terrain.LastStats : null;
            isComplete = StreamingQuiescence.IsQuiesced(
                             _references!.LastStats, terrainStatsForQuiescence, strict: false)
                         && !ceilingNeedsAnotherPass;
            // Strict variant for one-shot consumers (2D map EXPORT tiles): also waits out the
            // texture-withheld window. The live overlay keeps keying on the loose IsComplete —
            // a pinned ReferenceTexturePending would make it re-render forever.
            isFullySettled = StreamingQuiescence.IsQuiesced(
                                 _references.LastStats, terrainStatsForQuiescence, strict: true)
                             && !ceilingNeedsAnotherPass;
            // The visible cells whose ground is not in this pass's depth: those missing when the pass began
            // (TerrainCellsPending) less those uploaded, and so drawn, in it. Ground cells build on worker threads, so
            // the first passes draw partly buried objects whole. A pass that stopped before its cells were gathered
            // counts as one cell short.
            groundCellsPending = terrainStatsForQuiescence is not { } groundStats
                ? 0
                : groundStats.TerrainDemandIncomplete
                    ? Math.Max(1, groundStats.TerrainCellsPending)
                    : Math.Max(0, groundStats.TerrainCellsPending - groundStats.NewUploads);
            _gpu12.PumpDebugMessages();
        }
        catch (Exception ex)
        {
            // The render failed mid-record, so the shared target's resource state may be
            // inconsistent. EndFrame already submitted whatever was recorded; drain the GPU before
            // dropping the shared target so the next request rebuilds it cleanly (and we never
            // release a resource the GPU still references).
            try
            {
                _commandRecorder12?.WaitForGpuIdle();
            }
            catch (Exception waitEx)
            {
                Log.Warn("WaitForGpuIdle after top-down failure threw: {0}", waitEx.Message);
            }

            _topDownTarget?.Dispose();
            _topDownTarget = null;
            _topDownTargetW = _topDownTargetH = 0;
            Log.Warn("WorldView3DControl: top-down render failed: {0}", ex.Message);
            try
            {
                _gpu12?.PumpDebugMessages();
            }
            catch (Exception pumpEx)
            {
                Log.Warn("PumpDebugMessages threw: {0}", pumpEx.Message);
            }

            return null;
        }
        finally
        {
            _references.ShowInitiallyDisabled = prevShowDisabled;
            // Deliberately NOT restoring the 3D view's category filter here. The two sets genuinely
            // differ (this control hides Sky, the 2D map legend hides nothing), so restoring per pass
            // was two REAL filter changes per overlay render, and each one invalidates the cull cache
            // outright — measured cullVeto=Invalidated on 205/205 WastelandNV zoom-to-fit passes,
            // costing a full 1.29 M-candidate re-cull (85-190 ms) on every one. The live frame path
            // re-asserts its own set before it renders (WorldView3DControl.Frame.cs), which is the
            // only moment the live value has to be correct, so nothing observable changes.
            _references.StreamingThrottled = prevRefThrottled;
            _terrain.StreamingThrottled = prevTerrainThrottled;
            UpdateTextureMemoryAdmission();
        }

        // Off the UI thread: wait for the submission fence, then map + downsample. The target is
        // SHARED/reused across requests, so the body must NOT dispose it (RecordReadback left the
        // color target back in RenderTarget state for the next Bind). Teardown disposes it in
        // DisposeRenderResources, which first drains _topDownReadbackTask so this map completes
        // before the resource is released. The fence is captured HERE: the body must not dereference
        // _gpu12, which the UI thread nulls during teardown while this task is still in flight.
        var frameFence = _gpu12!.FrameFence;
        // Snapshot diagnostics before the async readback. LastStats is reset by the next render,
        // while these values belong to the exact pixels returned below (and let the 2D verification
        // harness prove that SpeedTree geometry participated in the top-down pass).
        var referenceStats = _references!.LastStats;
        var referenceInstances = referenceStats.ReferenceInstances;
        var referenceDrawn = referenceStats.ReferenceDrawn;
        var referencesAbandoned = referenceStats.ReferencePassAbandoned;
        var referencesToShow = Math.Max(0, referenceStats.ReferenceCandidates - referenceStats.ReferenceCulled);
        var referenceDrawsTruncated = _references.LastFrameDrawsTruncated;
        var speedTreeBranchInstances = referenceStats.ReferenceSpeedTreeBranchInstances;
        var speedTreeLeafInstances = referenceStats.ReferenceSpeedTreeLeafInstances;
        var speedTreeBillboardInstances = referenceStats.ReferenceSpeedTreeBillboardInstances;

        // Per-pass cost attribution for the 2D map's convergence benchmark. Without this the map's
        // own trace only shows total request duration, which cannot distinguish "the pass is
        // expensive" (cull/resolve/draw over a whole worldspace) from "there are many passes"
        // (streaming backlog) — the two need opposite fixes.
        if (Map2DProfilerTrace.IsEnabled)
        {
            var terrainStats = _terrain.LastStats;
            Map2DProfilerTrace.Event("topdown-render-stats", string.Concat(
                string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"cells={referenceStats.ReferenceCellsVisited} candidates={referenceStats.ReferenceCandidates} "),
                string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"culled={referenceStats.ReferenceCulled} drawn={referenceStats.ReferenceDrawn} "),
                string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"cullMs={referenceStats.ReferenceCullMilliseconds:F1} batchMs={referenceStats.ReferenceBatchBuildMilliseconds:F1} "),
                string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"opaqueSubmitMs={referenceStats.ReferenceOpaqueSubmissionMilliseconds:F1} " +
                    $"blendSubmitMs={referenceStats.ReferenceBlendedSubmissionMilliseconds:F1} "),
                string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"refCpuMs={referenceStats.CpuFrameMilliseconds:F1} "),
                string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"submeshDraws={referenceStats.ReferenceSubmeshDraws} srvBinds={referenceStats.ReferenceSrvBinds} "),
                string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"meshMissing={referenceStats.ReferenceMeshMissing} texPending={referenceStats.ReferenceTexturePending} "),
                string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"decodeReq={referenceStats.ReferenceDecodeRequests} decodeQueued={referenceStats.ReferenceQueuedDecodes} "),
                string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"decodeStarts={referenceStats.ReferenceDecodeStarts} decodeActive={referenceStats.ReferenceActiveDecodes} "),
                string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"meshUploads={referenceStats.ReferenceGpuUploads} cacheMiss={referenceStats.ReferenceMeshCacheMisses} "),
                string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"texResolveQueued={referenceStats.ReferenceTextureQueuedResolves} texResolveActive={referenceStats.ReferenceTextureActiveResolves} "),
                string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"texPendResolve={referenceStats.ReferenceTexturePendingResolves} texPendUpload={referenceStats.ReferenceTexturePendingUploads} "),
                string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"cullCacheHit={referenceStats.ReferenceCullCacheHit} cullVeto={referenceStats.ReferenceCullCacheVeto} batchReuse={referenceStats.ReferenceBatchesReused} "),
                string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"abandoned={referencesAbandoned} drawsTruncated={referenceDrawsTruncated} "),
                string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"terrainCpuMs={terrainStats.CpuFrameMilliseconds:F1} terrainNewUploads={terrainStats.NewUploads} "),
                string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"terrainPending={terrainStats.TerrainCellsPending} groundPending={groundCellsPending} "),
                string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"terrainDraws={terrainStats.TerrainDraws} terrainTruncated={terrainStats.TerrainDrawsTruncated} "),
                string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"terrainVisible={terrainStats.VisibleCandidates} terrainTexMiss={terrainStats.TextureCacheMisses} "),
                string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"terrainTexPendResolve={terrainStats.TexturePendingResolves} terrainTexPendUpload={terrainStats.TexturePendingUploads} "),
                string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"terrainDepth={terrainDepthEnabled} pxPerCell={pixelsPerCell:F1} ssPixels={ssWidth}x{ssHeight}")));
        }

        var readbackTask = Task.Run(() =>
        {
            WaitForFrameFence(frameFence, fenceValue);
            ct.ThrowIfCancellationRequested();
            var ssBytes = target.ReadbackToBytes();
            var pixels = supersample > 1
                ? NifSpriteRenderer.Downsample(ssBytes, ssWidth, ssHeight, supersample)
                : ssBytes;
            return new TopDownRender(pixels, finalW, finalH,
                worldMinX, worldMaxX, worldMinY, worldMaxY, isComplete, isFullySettled,
                referenceInstances, referenceDrawn,
                speedTreeBranchInstances, speedTreeLeafInstances, speedTreeBillboardInstances,
                waterNotDrawnReason, groundCellsPending, referencesAbandoned, referencesToShow);
        });
        _topDownReadbackTask = readbackTask;
        try
        {
            return await readbackTask;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        finally
        {
            if (ReferenceEquals(_topDownReadbackTask, readbackTask))
            {
                _topDownReadbackTask = null;
            }
        }
    }

    /// <summary>
    ///     Reads, once and on the UI thread, everything the top-down pass reads from the control's fields and
    ///     XAML, after its world sync (R1 cut C1). The world context is resolved here, so the b3 bind and the
    ///     tonemap it resolves see the world the sync selected without reading the worldspace picker.
    /// </summary>
    private TopDownFrameInputs ReadTopDownFrameInputs() => new(
        World: ResolveFrameWorldContext(),
        MaxFinalDimension: TopDownMaxFinalDimension,
        CellSize: _cellSize,
        CameraNearPlane: _camera.NearPlane);

    /// <summary>
    ///     Blocks until <paramref name="fence" /> reaches <paramref name="value" />. Safe to
    ///     call off the UI thread (fence read + event are thread-safe). The fence is a parameter, not
    ///     read from <c>_gpu12</c>, because callers run on worker threads after teardown may have
    ///     nulled the field. Always completes (the offscreen frame is a single submission), so callers
    ///     can dispose GPU resources afterwards safely.
    /// </summary>
    private static void WaitForFrameFence(Vortice.Direct3D12.ID3D12Fence fence, ulong value)
    {
        if (fence.CompletedValue >= value) return;
        using var ev = new AutoResetEvent(false);
        BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12.D3D12FenceWaiter.WaitForFence(
            fence, value, ev);
    }
}
