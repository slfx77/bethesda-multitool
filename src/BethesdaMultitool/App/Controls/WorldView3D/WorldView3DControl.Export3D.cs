using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.WorldData.Water;

namespace BethesdaMultitool;

/// <summary>
///     Offscreen render path for the dedicated 3D export (the right-panel Export tab → WorldView3DExportPanel
///     → <c>OnExportButtonClick</c>). Renders one tile of an orthographic / isometric /
///     trimetric projection of the active worldspace into a reused <see cref="GpuOffscreenSceneTarget12" />
///     and reads it back to BGRA. Unlike the 2D map's top-down overlay (<see cref="ITopDownSceneRenderer" />,
///     which forces lighting + fog OFF), the export honors the dialog's lighting/fog/visibility choices and
///     draws the FULL coloured scene (terrain + references + water + optional navmesh/collision/grid).
///     <para>
///         Tiles come from <see cref="OrthoViewProjBuilder.BuildViewProjTile" /> — off-center sub-frustums
///         of one global ortho projection, so they stitch seamlessly at any elevation (the property
///         <c>OrthoViewProjBuilderTests.BuildViewProjTile_IsometricTilesSubdivideClipExactly</c> locks).
///     </para>
/// </summary>
public sealed partial class WorldView3DControl
{
    /// <summary>
    ///     Per-tile offscreen edge cap. Tiling delivers resolution beyond this; one MSAA target at
    ///     this size is the memory ceiling per tile (~160 MiB at 4× MSAA; the 1-sample path additionally
    ///     supersamples 2×, so raising this risks exceeding the D3D12 16384 texture limit). Matches the
    ///     top-down overlay's conservative bound. This is NOT the output-size cap — see
    ///     <see cref="Export3DMaxImageDimension" />.
    /// </summary>
    private const int Export3DMaxTileDimension = 2048;

    /// <summary>
    ///     Long-edge cap for a NON-tiled export's single output PNG, rendered internally tiled
    ///     and stitched (<see cref="Core.Formats.Nif.Rendering.Export.ExportTileStitcher" />). 16384
    ///     matches <see cref="WorldMapExporter" />'s non-tiled cap; the stitched RGBA buffer at this size
    ///     is 1 GiB (managed-array ceiling would allow ~23k). Tiled exports have no overall cap.
    /// </summary>
    private const int Export3DMaxImageDimension = 16384;

    // Reused across export tiles (all the same size); separate from the top-down overlay target so the
    // two don't fight over dimensions. Disposed in DisposeRenderResources via DisposeExport3DTarget().
    private GpuOffscreenSceneTarget12? _export3DTarget;
    private int _export3DTargetH;
    private int _export3DTargetW;

    // The export's own water depth slot (owner report of December 21: export water looked drawn fully opaque, its
    // surface pattern far stronger than in the 3D view). With no scene depth each game's water shader takes its
    // no-depth branch and writes alpha 1, so the ripple-lit body covered the whole pixel; the 2D map's overlay hands
    // its water its own orthographic depth and shows the water column. Its own slot, as the overlay's: an export list
    // can still be in flight when the overlay rewrites the overlay's slot. Reserved early (Lifecycle.cs), forgotten
    // with the heap (Device.cs).
    private readonly TopDownWaterDepth _export3DWaterDepth = new();

    /// <summary>True when the D3D12 backend + scene renderers are ready for an offscreen export.</summary>
    internal bool CanRenderProjectionExport => CanRenderTopDownCore;

    internal void DisposeExport3DTarget()
    {
        _export3DTarget?.Dispose();
        _export3DTarget = null;
        _export3DTargetW = _export3DTargetH = 0;
    }

    /// <summary>
    ///     Reads, once and on the UI thread, what one export tile reads from the control's fields and XAML
    ///     besides its arguments (R1 cut C1): the world context for its tonemap and b3 bind, and the live
    ///     camera's near plane and position (its height still splits translucent references around water).
    /// </summary>
    private ExportTileFrameInputs ReadExportTileFrameInputs() => new(
        World: ResolveFrameWorldContext(),
        CameraNearPlane: _camera.NearPlane,
        CameraPosition: _camera.Position,
        HdrGuiActive: HdrGuiActive);

    /// <summary>
    ///     Renders one export tile from a prebuilt ortho/iso/tri <paramref name="viewProj" /> + cull
    ///     <paramref name="cylinder" />, its water mirroring <paramref name="mirroredSky" />, honouring <paramref name="opts" />. MUST be called on the UI
    ///     thread (records + submits D3D12 commands). <paramref name="capturePolicy" /> decides from THIS
    ///     pass's streaming status whether to pay for the resolve/readback; only that fence wait + CPU
    ///     copy run on a worker thread. The caller (<see cref="RunProjectionExportAsync" />) runs with the
    ///     live render loop paused and re-requests each tile until the result carries a readback
    ///     (time-boxed).
    /// </summary>
    internal async Task<Export3DRenderResult?> RenderProjectionTileAsync(
        Matrix4x4 viewProj, ExportTileMirroredSky mirroredSky, VisibilityCylinder cylinder, Vector3 leafRight, Vector3 leafUp,
        Vector3 shadingEye, int pixelWidth, int pixelHeight, Export3DOptions opts,
        ExportTileCapturePolicy capturePolicy, CancellationToken ct)
    {
        if (!CanRenderProjectionExport) return null;
        if (pixelWidth <= 0 || pixelHeight <= 0) return null;
        ct.ThrowIfCancellationRequested();
        if (InheritedStateTrace.IsEnabled)
        {
            TraceInheritedState(InheritedStateTracePass.Export, InheritedStateTracePhase.Enter);
        }

        var finalW = Math.Clamp(pixelWidth, 1, Export3DMaxTileDimension);
        var finalH = Math.Clamp(pixelHeight, 1, Export3DMaxTileDimension);
        // MSAA targets do their own edge AA → skip the supersample multiply (memory-neutral); 1-sample
        // targets supersample 2× then box-downsample, mirroring the top-down overlay.
        var supersample = _gpu12!.SceneSampleCount > 1 ? 1 : TopDownSupersample;
        var ssWidth = finalW * supersample;
        var ssHeight = finalH * supersample;

        GpuOffscreenSceneTarget12 target;
        try
        {
            if (_export3DTarget is null || _export3DTargetW != ssWidth || _export3DTargetH != ssHeight)
            {
                _export3DTarget?.Dispose();
                _export3DTarget = new GpuOffscreenSceneTarget12(_gpu12!, ssWidth, ssHeight);
                _export3DTargetW = ssWidth;
                _export3DTargetH = ssHeight;
            }

            target = _export3DTarget;
        }
        catch (Exception ex)
        {
            Log.Warn("WorldView3DControl: 3D export target alloc failed: {0}", ex.Message);
            DisposeExport3DTarget();
            return null;
        }

        ulong fenceValue;
        bool isComplete;
        bool isFullySettled;
        var captureReadback = false;
        var prevShowDisabled = _references!.ShowInitiallyDisabled;
        var prevShowGrass = _references.ShowGrass;
        var prevRefThrottled = _references.StreamingThrottled;
        var prevTerrainThrottled = _terrain!.StreamingThrottled;
        // BindAtmosphereConstants reads the live _show* lighting/fog/sky gates; override them with the
        // dialog's choices for the duration of the capture so the export is authoritative, then restore.
        var prevShowLighting = _showLighting;
        var prevShowFog = _showFog;
        var prevShowSky = _showSky;
        var prevShowMarkers = _references.ShowMarkers;
        try
        {
            UpdateTextureMemoryAdmission(exactPass: true);
            _references.ShowInitiallyDisabled = opts.ShowDisabled;
            _references.ShowGrass = opts.ShowGrass;
            _references.ShowMarkers = opts.ShowMarkers;
            _references.SetHiddenCategories(opts.HiddenCategories);
            _references.StreamingThrottled = false;
            _terrain.StreamingThrottled = false;
            _showLighting = opts.EnableLighting;
            _showFog = opts.EnableFog;
            _showSky = false; // sky dome is camera-centered (misplaced in ortho); export draws the clear

            // The water column under each pixel, as the 2D map's overlay draws it: the depth of the ground this tile
            // draws. Only for the games whose water the overlay draws that way, and only over drawn ground; the
            // others keep the depthless draw.
            var waterDepthIndex = NoDepthSrv;
            var exportWaterDepth = opts.ShowWater && opts.ShowTerrain && _water is not null &&
                                   ZenithWater.IsRead(_data?.Game ?? Core.Games.BethesdaGame.Unknown);
            if (exportWaterDepth)
            {
                _export3DWaterDepth.Reserve(_cbvSrvUavHeap12!); // early with the 3D surface (Lifecycle.cs); else here
            }

            var waterDepthReady = exportWaterDepth &&
                                  _export3DWaterDepth.TryPrepare(_gpu12!, target, out waterDepthIndex);

            var recorder = _commandRecorder12!;
            recorder.BeginFrame();
            try
            {
                var cmd = recorder.CommandList;
                _deletionQueue12!.Tick();
                _gpu12!.VideoMemory.Tick();
                _ringBuffer12!.ResetFrame(recorder.FrameIndex);
                _cbvSrvUavHeap12!.BeginFrame(recorder.FrameIndex);
                _gpu12!.PumpDebugMessages();

                cmd.SetDescriptorHeaps(1, new[] { _cbvSrvUavHeap12.Heap });
                cmd.SetGraphicsRootSignature(_rootSignature12!.RootSignature);

                // Match the live frame and the scene-capture path: light the scene AND resolve the
                // HDR→SDR readback with the SAME engine imagespace tonemap. Without this the export
                // target keeps its ClampDefaults operator (GpuOffscreenSceneTarget12 ctor) while
                // BindAtmosphereConstants lights the scene at engine-HDR scale, so the exported PNG
                // comes out washed out. AdaptFactor=1 = a deterministic offscreen exposure sample (no
                // temporal eye-adaptation), the same contract the scene-capture readback uses.
                // The tile reads the control's fields and XAML once, here, where it first needs the world
                // (R1 C1); the lighting, fog and sky overrides above stay field writes the b3 bind reads.
                var exportInputs = ReadExportTileFrameInputs();
                var tonemap = ResolveTonemapSettings(exportInputs.World) with { AdaptFactor = 1f };
                target.TonemapSettings = tonemap;

                // Absolute matrices (no camera-relative origin); the ortho eye as the shading camera so
                // specular reads parallel. enableFog is forced OFF to match the live projection view: the
                // shader measures fog as distance from the camera, and the ortho eye sits 1,000,000 units
                // away, so the fog factor saturates and the whole frame collapses to a flat fog wash.
                // enableShadows off: this path never records a shadow pass, so sampling the live
                // view's cached map here would apply stale shadows to a differently-lit ortho export.
                // The export's own Lighting choice, not this view's toggles (followViewToggles: false), as the 2D
                // map's overlay binds it: the sky dome is off above (a parallel view never shows it), and with the
                // view's Sky toggle the water's sky reflection went off too, so lit water reflected only its WATR
                // colour and came out near black (owner report of December 19, REPCONN at 1x orthographic). Lit, the
                // water reflects the sky's zenith at the export's hour; unlit it keeps the WATR colour.
                BindAtmosphereConstants(
                    cmd, recorder.FrameIndex, exportInputs.World, enableFog: false, enableLighting: opts.EnableLighting,
                    cameraRelative: false, shadingCameraPosOverride: shadingEye, enableShadows: false,
                    lightVisibility: cylinder, tonemapOverride: tonemap,
                    lightViewProjection: viewProj,
                    lightViewportWidth: target.Width,
                    lightViewportHeight: target.Height,
                    followViewToggles: false);

                target.Bind(cmd);

                // The sky this tile's water mirrors, drawn as the live frame draws its own, with the tile's hour and
                // weather (owner report of December 22: the isometric export's water was barely visible).
                var waterMirrorsSky = waterDepthReady && opts.EnableLighting && TryRenderCaptureWaterReflection(
                    cmd, mirroredSky.ViewProj,
                    GpuTonemapSettings.ResolveSceneSkyColorTransform(
                        tonemap, _data?.Game ?? Core.Games.BethesdaGame.Unknown,
                        exportInputs.HdrGuiActive && Environment.GetEnvironmentVariable("FALLOUT_VIEWER_HDR") != "0",
                        isInterior: false),
                    target, exportInputs.World, (leafRight, leafUp));

                // Leaf cards re-face the ortho camera basis (top-down → flat in the ground plane).
                // Pin wind strength/time through the capture rig so repeated settlement passes cannot
                // reset the live rig's integrated oscillator history. FNV TallGrass retains its recovered
                // five-unit minimum bend at zero weather strength; Animations controls rest.
                _references.SetLeafBillboardBasis(leafRight, leafUp);
                _references.SetWindForCapture(WindDirection, 0f, 0f);
                // This path renders the legacy split (below-water partition + deferred blends) by
                // design — ortho exports never stream. The routing flag is per-frame host state on
                // the SHARED renderer: without this reset, an export after a live FNV water frame
                // built its batches under a stale-true flag and depth-writing blends drew after
                // water with no z-write (neither the stream nor the legacy order).
                _references.SetTransparencyStreamActive(false);

                if (opts.ShowTerrain) _terrain!.Render(viewProj, cylinder);
                // Defer blended reference submeshes until after water so water never paints over them
                // (mirrors the live frame). cullViewProj == viewProj (absolute coords, no camera-relative).
                if (opts.ShowReferences)
                {
                    _references.Render(
                        viewProj, cylinder, deferBlended: true, cullViewProj: viewProj,
                        cameraPosition: shadingEye,
                        cameraForward: Vector3.Normalize(Vector3.Cross(leafUp, leafRight)));
                }

                var exportWaterPartitioned = false;
                if (opts.ShowWater && _water is not null)
                {
                    _water.SetNifWaterPlanes(_references.NifWaterPlanes);
                    _water.SetSceneDepth(NoDepthSrv, exportInputs.CameraNearPlane, _camera.FarPlane);
                    // Same below-water split as the live frame: water writes no depth, so submerged
                    // translucent geometry has to be issued BEFORE the surface or it composites on
                    // top of it. Exports previously had no split at all, so every underwater decal
                    // came out sitting on the water.
                    if (opts.ShowReferences && _water.HasVisibleWaterToPartition(cylinder))
                    {
                        _references.SetSceneDepth(NoDepthSrv, exportInputs.CameraNearPlane, _camera.FarPlane);
                        _references.RenderBlendedDeferredBelowWater(_water, exportInputs.CameraPosition.Z);
                        exportWaterPartitioned = true;
                    }

                    // The tile's depth after every opaque writer, read as the orthographic depth it is, along the view.
                    if (waterDepthReady && _export3DWaterDepth.TryBeginWaterPass(cmd, target))
                    {
                        _water.SetOrthographicSceneDepth(waterDepthIndex, OrthoViewProjBuilder.DepthRange.ZNear,
                            OrthoViewProjBuilder.DepthRange.ZFar, _export3DWaterDepth.SampleCount,
                            Vector3.Normalize(Vector3.Cross(leafUp, leafRight)), mirroredSky.FramingDistance);
                    }

                    // The tile's own mirrored sky, never the live window's: the lookup is in screen space, so left bound
                    // the tile sampled the window's mirrored sky stretched across the export. Without one (the setting
                    // is off, or the target failed) the weather's clouds are laid over the world, as on the 2D map. The
                    // live frame re-binds its own.
                    _water.SetWaterReflection(waterMirrorsSky ? _waterReflectionSrv!.Value.BindlessIndex : null,
                        (uint)target.Width, (uint)target.Height);
                    BindMirroredClouds(exportInputs.World, null, _gameHour);
                    // Pinned water clock, matching the SetWindForCapture(dir, 0, 0) pose pin this path
                    // already does for references: exports are one-shot snapshots, so a live clock made the
                    // water phase depend on wall-clock at export time (byte-unstable re-exports).
                    _water.RenderAtTime(viewProj, cylinder, default, 0f, isPerspectiveProjection: false);
                    _export3DWaterDepth.EndWaterPass(cmd, target);
                    // Back to the perspective lane and no depth, as the live frame expects to find it.
                    _water.SetSceneDepth(NoDepthSrv, exportInputs.CameraNearPlane, _camera.FarPlane);
                }

                if (opts.ShowReferences)
                {
                    // Orthographic exports have no perspective-compatible scene-depth SRV; clear
                    // any live-frame binding retained on the shared renderer and use its DSV PSO.
                    _references.SetSceneDepth(NoDepthSrv, exportInputs.CameraNearPlane, _camera.FarPlane);
                    if (exportWaterPartitioned && _water is not null)
                    {
                        _references.RenderBlendedDeferredAtOrAboveWater(_water, exportInputs.CameraPosition.Z);
                    }
                    else
                    {
                        _references.RenderBlendedDeferred();
                    }
                }

                if (opts.ShowNavMesh) _navMesh?.Render(viewProj, cylinder);
                // An offscreen export has no XAML composition scale, so the analytic overlay keeps
                // its scale-1 profile in supersample pixels. It therefore becomes proportionally
                // finer in the downsampled PNG; changing that established export style is separate
                // from keeping the live SwapChainPanel overlay constant in DIPs.
                if (opts.ShowReferences && opts.ShowCollision)
                {
                    _collisionDebug?.Render(
                        viewProj, cylinder, ssWidth, ssHeight,
                        showReferences: opts.ShowReferences,
                        hiddenCategories: opts.HiddenCategories);
                }

                if (opts.ShowGrid) _cellGrid?.Render(viewProj, cylinder);

                // Gate only on the layers THIS render drew: a disabled layer's LastStats is stale (frozen
                // from the last live frame, since the live loop is detached during export) and could either
                // wedge the settle loop or falsely pass it. Strict additionally waits out the
                // texture-withheld window (ReferenceTexturePending) so no submesh is missing from the PNG.
                // Sample BEFORE the capture decision so a grace-mature pass that starts loading again does
                // not read back or save an incomplete frame.
                var refStats = opts.ShowReferences ? _references.LastStats : null;
                var terrainStats = opts.ShowTerrain ? _terrain.LastStats : null;
                isComplete = StreamingQuiescence.IsQuiesced(refStats, terrainStats, strict: false);
                isFullySettled = StreamingQuiescence.IsQuiesced(refStats, terrainStats, strict: true);
                // A pass that drew no placed object is never the tile, even at the time box (REPCONN's meshes
                // missing from an export, December 19): the next pass fills it, up to the last escape.
                captureReadback = ExportTileCaptureDecision.ShouldCapture(
                    capturePolicy, isComplete, isFullySettled, refStats?.ReferencePassAbandoned == true);
                if (InheritedStateTrace.IsEnabled)
                {
                    TraceInheritedState(
                        InheritedStateTracePass.Export,
                        InheritedStateTracePhase.Exit,
                        new Dictionary<string, object?>(StringComparer.Ordinal)
                        {
                            ["capturePolicy"] = capturePolicy.ToString(),
                            ["isComplete"] = isComplete,
                            ["isFullySettled"] = isFullySettled,
                            ["readbackRecorded"] = captureReadback
                        });
                }

                _export3DWaterDepth.Restore(cmd, target);
                if (captureReadback)
                {
                    // A tile saved with draws the ring could not hold lacks those objects: say so in the log, as the
                    // live view's statistics line does, so a missing building is told from one still streaming.
                    if (opts.ShowReferences && _references.LastFrameDrawsTruncated > 0)
                    {
                        Log.Warn("3D export: a tile was saved with {0:N0} object draws left out (the frame's upload ring was full).",
                            _references.LastFrameDrawsTruncated);
                    }

                    target.RecordReadback(recorder);
                }
                else
                {
                    target.FinishFrameWithoutReadback(cmd);
                }
            }
            finally
            {
                try
                {
                    // A pass that failed after the depth hand-over still submits a self-consistent list, as the
                    // overlay's failure path does; after a completed pass this records nothing.
                    _export3DWaterDepth.Restore(recorder.CommandList, target);
                }
                finally
                {
                    recorder.EndFrame();
                }
            }

            fenceValue = recorder.LastSubmittedFenceValue;
            _gpu12.PumpDebugMessages();
        }
        catch (Exception ex)
        {
            try
            {
                _commandRecorder12?.WaitForGpuIdle();
            }
            catch (Exception waitEx)
            {
                Log.Warn("WaitForGpuIdle after 3D export failure threw: {0}", waitEx.Message);
            }

            DisposeExport3DTarget();
            Log.Warn("WorldView3DControl: 3D export render failed: {0}", ex.Message);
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
            _references.ShowGrass = prevShowGrass;
            _references.ShowMarkers = prevShowMarkers;
            _references.SetHiddenCategories(_hiddenCategories);
            _references.StreamingThrottled = prevRefThrottled;
            _terrain.StreamingThrottled = prevTerrainThrottled;
            UpdateTextureMemoryAdmission();
            _showLighting = prevShowLighting;
            _showFog = prevShowFog;
            _showSky = prevShowSky;
        }

        if (!captureReadback)
        {
            // The command recorder enforces its frames-in-flight fence before recycling frame resources;
            // no CPU-visible resource is consumed by this status-only pass, so an immediate wait is waste.
            return new Export3DRenderResult(null, isComplete, isFullySettled);
        }

        var frameFence = _gpu12!.FrameFence;
        try
        {
            var readback = await Task.Run(() =>
            {
                WaitForFrameFence(frameFence, fenceValue);
                ct.ThrowIfCancellationRequested();
                var ssBytes = target.ReadbackToBytes(); // BGRA
                var pixels = supersample > 1
                    ? NifSpriteRenderer.Downsample(ssBytes, ssWidth, ssHeight, supersample)
                    : ssBytes;
                return new Export3DTile(pixels, finalW, finalH);
            }, ct);
            return new Export3DRenderResult(readback, isComplete, isFullySettled);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }
}

/// <summary>Visibility + atmosphere choices for a 3D export, mirroring the viewer's own toggles.</summary>
internal sealed record Export3DOptions(
    bool ShowTerrain,
    bool ShowReferences,
    bool ShowGrass,
    bool ShowWater,
    bool ShowNavMesh,
    bool ShowCollision,
    bool ShowGrid,
    bool ShowDisabled,
    bool ShowMarkers,
    bool EnableLighting,
    bool EnableFog,
    IReadOnlyCollection<PlacedObjectCategory> HiddenCategories);

/// <summary>One captured export tile: tightly-packed BGRA pixels plus its output dimensions.</summary>
internal sealed record Export3DTile(byte[] Bgra, int Width, int Height);

/// <summary>
///     Status from one rendered pass. <see cref="Readback" /> is present only when the current-frame
///     capture policy accepted this pass. <see cref="IsComplete" /> is false while meshes/textures are
///     actively streaming; <see cref="IsFullySettled" /> additionally requires no submesh withheld on
///     pending textures (<see cref="StreamingQuiescence" /> strict mode).
/// </summary>
internal sealed record Export3DRenderResult(
    Export3DTile? Readback,
    bool IsComplete,
    bool IsFullySettled);
