using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Procedural;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Water;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.WorldData.Detail;

namespace BethesdaMultitool;

/// <summary>
///     Headless perspective scene capture for the renderer profiler (verification + visual regression).
///     Unlike the ortho 3D export (<see cref="RenderProjectionTileAsync" />, which forces the sky OFF) and
///     the 2D top-down overlay (lighting/fog forced off), this renders the LIVE perspective view — sky dome
///     + sun/moon billboards included — from the current camera pose into the offscreen target and reads it
///     back to BGRA, so a captured PNG is exactly what the interactive viewer shows. Drives the camera /
///     worldspace / weather by the profiler so a specific scene (e.g. Mojave Wasteland, NVWastelandClear,
///     camera pointed up) can be captured without manual interaction.
/// </summary>
public sealed partial class WorldView3DControl
{
    /// <summary>
    ///     Long-edge limit for a one-shot perspective capture. Unlike projection export tiles,
    ///     a perspective frame is not stitched, so applying <see cref="Export3DMaxTileDimension" />
    ///     here silently changed the requested dimensions (for example 2560x1440 became
    ///     2048x1440) and broke the profiler's exact-size contract. This matches the profiler CLI
    ///     limit and the D3D12 maximum texture dimension; allocation can still fail cleanly when a
    ///     requested target is too large for the available GPU memory.
    /// </summary>
    private const int PerspectiveCaptureMaxDimension = 16384;

    /// <summary>
    ///     Sample count the capture's depth SRV reports to the water/reference shaders. 1 whenever
    ///     the SRV views the target's single-sample MAX-resolved depth copy (the preferred MSAA
    ///     path); the raw target sample count only on the legacy multisampled-binding fallback.
    /// </summary>
    private int _captureDepthSampleCount = 1;

    // Bindless SRV slot for the CAPTURE target's depth (distinct from _depthSrv, which views the live
    // swap-chain depth). Allocated once, SRV rewritten per capture — captures are sequential (each
    // waits its frame fence), so rewriting in place never races an in-flight read.
    private BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12.GpuDescriptorHeapAllocator12.PersistentAllocation?
        _captureDepthSrv;

    private BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12.GpuDescriptorHeapAllocator12.PersistentAllocation?
        _captureWaterOpaqueSnapshotSrv;

    /// <summary>
    ///     True when THIS capture rendered and bound its own planar sky-reflection target
    ///     (rather than falling back to the shader's 2-row gradient stand-in). Surfaced in the parity
    ///     line so a capture can never silently be a different renderer from the live view.
    /// </summary>
    private bool _captureWaterReflectionBound;

    /// <summary>
    ///     True when the capture's reflection target carried mirrored SCENE content (the
    ///     Oblivion WATER007 arm) rather than the sky-only mirror — surfaced in the parity line.
    /// </summary>
    private bool _captureWaterReflectionScene;

    /// <summary>
    ///     Strongly-typed subset of the most recent offscreen capture state. Acceptance scenarios
    ///     consume this immediately after <see cref="Profiler_CaptureSceneAsync" /> returns; clearing
    ///     it at capture start prevents a failed capture from reusing stale structural evidence.
    /// </summary>
    internal RendererProfilerScenarioSnapshot? Profiler_LastCaptureScenarioSnapshot { get; private set; }

    internal string? Profiler_ActiveWeatherEditorId =>
        ResolveSelectedWeatherTransition(ResolveFrameWorldContext()).CurrentWeather?.EditorId;

    internal string? Profiler_SelectedWorldspaceEditorId =>
        _data is null || _selectedInterior is not null
            ? null
            : SelectedWorldspaceEditorId(WorldspaceComboBox.SelectedIndex);

    /// <summary>
    ///     Profiler hook: true once reference streaming has quiesced — no queued/active mesh decodes, no
    ///     pending texture resolves/uploads, and no submesh withheld waiting on its textures. Captures that
    ///     fire on a fixed delay instead race cold texture resolution (e.g. the first-touch alpha-weighted
    ///     leaf-atlas mip rebuilds) and bake placeholder-white leaf cards into the frame.
    /// </summary>
    internal bool Profiler_IsReferenceStreamingQuiesced =>
        // Disabled layers MUST contribute null: their renderers retain LastStats from the last frame
        // they drew, and waiting on those stale counters can deadlock a capture of the remaining
        // layers. Terrain was previously omitted entirely; references were previously passed even
        // while the Meshes parent was off. The Fallout 76 ground grids (FO76-CLIPMAP-DRAW addendum B9) join under
        // the same rule: their stats only while terrain is shown and the last live frame drew them, with the pending
        // levels taken for this camera; in such a frame the near terrain did not run, so its stats go null (A1).
        StreamingQuiescence.IsQuiesced(
            _showReferences ? _references?.LastStats : null,
            terrain: Core.WorldData.TerrainClipmap.TerrainClipmapViewPolicy.NearGateStats(
                _showTerrain, _terrainClipmapLiveFrameDrawn, _terrain?.LastStats),
            strict: true,
            terrainClipmap: Core.WorldData.TerrainClipmap.TerrainClipmapViewPolicy.GateStats(
                _showTerrain, _terrainClipmapLiveFrameDrawn,
                _terrainClipmap?.StatsFor(new Vector2(_camera.Position.X, _camera.Position.Y))));

    /// <summary>
    ///     This frame's demand-set census for the capture completion gate (see
    ///     <see cref="CaptureSceneCensus" /> — completion is a FIXPOINT over consecutive censuses,
    ///     not a single quiescence sample). Disabled layers contribute nothing; the Fallout 76 ground
    ///     grids' stats join under the quiescence rule above (the near stats null in their frames).
    /// </summary>
    internal CaptureSceneCensus Profiler_CaptureSceneCensus =>
        CaptureSceneCensus.From(
            _showReferences ? _references?.LastStats : null,
            Core.WorldData.TerrainClipmap.TerrainClipmapViewPolicy.NearGateStats(
                _showTerrain, _terrainClipmapLiveFrameDrawn, _terrain?.LastStats),
            Core.WorldData.TerrainClipmap.TerrainClipmapViewPolicy.GateStats(
                _showTerrain, _terrainClipmapLiveFrameDrawn,
                _terrainClipmap?.StatsFor(new Vector2(_camera.Position.X, _camera.Position.Y))));

    /// <summary>
    ///     The scene-ready flag: true while the rendered scene holds the capture gate's fixpoint (nothing loading, the
    ///     census unchanged for about a second), false from the first frame something starts loading or the demand
    ///     moves. Watch it, or <see cref="_sceneSettlement" /> for the terms still loading, in a debugger.
    /// </summary>
    internal bool IsSceneSettled => _sceneSettlement.IsSettled;

    // Sampled after every live frame at the capture gate's cadence (SceneSettlementMonitor.SampleInterval).
    private SceneSettlementMonitor _sceneSettlement = new();
    private MapLoadProgress? _lastLoadProgress;

    /// <summary>Sampled live view counts for the active document's window status line.</summary>
    internal event Action<MapLoadProgress>? LoadProgressChanged;

    /// <summary>Reissue the next sample when returning to this view, even if the camera has not moved.</summary>
    internal void RefreshLoadProgress() => _lastLoadProgress = null;

    /// <summary>Samples the scene-ready flag after a live frame, when a sample is due (four times a second).</summary>
    private void ObserveSceneSettlement()
    {
        var timestamp = Stopwatch.GetTimestamp();
        if (_sceneFirstPresentedTimestamp == 0 || !_sceneSettlement.IsSampleDue(timestamp))
        {
            return;
        }

        _sceneSettlement.Observe(
            Profiler_CaptureSceneCensus,
            _showReferences ? _references?.LastStats.ReferenceBatchBuildTrigger ?? 0 : 0,
            timestamp);

        if (LoadProgressChanged is null) return;
        var progress = MapLoadProgress.FromLiveFrame(
            _showTerrain && !_terrainClipmapLiveFrameDrawn && _selectedInterior is null ? _terrain?.LastStats : null,
            _showReferences ? _references?.LastStats : null,
            IsSceneSettled);
        if (_lastLoadProgress == progress) return;
        _lastLoadProgress = progress;
        try
        {
            LoadProgressChanged(progress);
        }
        catch (Exception ex)
        {
            // A notification failure is not a failed GPU frame.
            Log.Warn("WorldView3DControl: failed to report map load progress: {0}", ex.Message);
        }
    }

    /// <summary>
    ///     EditorID of the worldspace picker entry at <paramref name="selectionIndex" /> ("(unlinked
    ///     exterior)" for the tail entry); null in interior mode, without data or for no selection. The
    ///     capture's scenario snapshot passes the index its <see cref="FrameWorldContext" /> resolved, so the
    ///     capture body reads no XAML (R1 C1).
    /// </summary>
    private string? SelectedWorldspaceEditorId(int selectionIndex)
    {
        if (_data is null || _selectedInterior is not null) return null;
        if (selectionIndex >= 0 && selectionIndex < _data.Worldspaces.Count)
        {
            return _data.Worldspaces[selectionIndex].EditorId;
        }

        return selectionIndex == _data.Worldspaces.Count ? "(unlinked exterior)" : null;
    }

    /// <summary>
    ///     Allocates (once) and rewrites the R32_Float depth SRV for the capture. MSAA targets
    ///     bind the single-sample MAX-resolved depth copy as a plain Texture2D (sampleCount 1):
    ///     shader reads through the bindless Texture2DMS space-3 alias proved unreliable for
    ///     late-written descriptor slots on shipped drivers (they intermittently returned the
    ///     slot's stale prior content — the live-window-sized depth "rectangle" / opaque-water
    ///     capture corruption), while the space-1 Texture2D path never misresolved. The read-only
    ///     DSV hardware GreaterEqual occlusion still uses the true multisampled depth.
    /// </summary>
    private bool TryEnsureCaptureDepthSrv(
        GpuOffscreenSceneTarget12 target, bool requireSnapshotCopy = false)
    {
        if (_gpu12 is null || _cbvSrvUavHeap12 is null)
        {
            return false;
        }

        _captureDepthSrv ??= _cbvSrvUavHeap12.AllocatePersistent();
        // The unified transparency stream keeps the live DSV WRITABLE for the whole blended+water
        // pass, so its depth SRV must view the post-opaque COPY on 1x targets too (the raw-depth
        // binding is only legal under the legacy read-only-DSV dance). When the copy cannot be
        // allocated, report no depth at all — the stream then degrades exactly like the live path
        // (NoDepthSrv) instead of sampling a bound depth buffer.
        var useResolved = (target.IsMsaa || requireSnapshotCopy) &&
                          target.TryEnsureResolvedDepthResource() &&
                          target.ResolvedDepthResource is not null;
        if (requireSnapshotCopy && !useResolved)
        {
            return false;
        }

        var depthResource = useResolved ? target.ResolvedDepthResource! : target.DepthResource;
        var msaaView = target.IsMsaa && !useResolved;
        var srvDesc = new Vortice.Direct3D12.ShaderResourceViewDescription
        {
            Format = Vortice.DXGI.Format.R32_Float,
            ViewDimension = msaaView
                ? Vortice.Direct3D12.ShaderResourceViewDimension.Texture2DMultisampled
                : Vortice.Direct3D12.ShaderResourceViewDimension.Texture2D,
            Shader4ComponentMapping = Vortice.Direct3D12.ShaderComponentMapping.Default
        };
        if (!msaaView)
        {
            srvDesc.Texture2D = new Vortice.Direct3D12.Texture2DShaderResourceView
            {
                MipLevels = 1,
                MostDetailedMip = 0
            };
        }

        _gpu12.Device.CreateShaderResourceView(depthResource, srvDesc, _captureDepthSrv.Value.Cpu);
        _captureDepthSampleCount = msaaView ? target.SampleCount : 1;
        return true;
    }

    /// <summary>
    ///     Renders the capture's own planar sky reflection — the same pass, in the same place in the
    ///     frame, as the live route in <c>WorldView3DControl.Frame.cs</c>.
    ///     <para>
    ///         A capture MUST NOT be a different renderer from the live view: coordinates are handed
    ///         over precisely so a reported artefact can be reproduced headlessly, and a capture that
    ///         quietly substituted the 2-row gradient stand-in made every reflection report
    ///         unreproducible from the pose that reported it.
    ///     </para>
    ///     <para>
    ///         The one thing that cannot be shared is the target: the water shader looks the
    ///         reflection up by normalized SCREEN UV, so it must be rasterized at the capture's own
    ///         aspect and reported with the capture's own extent. <see cref="TryEnsureWaterReflectionTarget" />
    ///         re-creates on an aspect change, so alternating live frames and captures is safe.
    ///     </para>
    /// </summary>
    /// <param name="animationTimeSeconds">
    ///     The capture's pinned clock, as the capture's own sky draw receives it; null keeps the live cloud scroll.
    ///     Without it the reflected clouds stood wherever the live scroll had stopped, so two launches of one pinned
    ///     capture reflected different clouds (R0 census, Dec 9: the New Vegas water poses).
    /// </param>
    private bool TryRenderCaptureWaterReflection(
        Vortice.Direct3D12.ID3D12GraphicsCommandList cmd,
        Matrix4x4 viewProjSky,
        SceneSkyColorTransform sceneSkyTransform,
        GpuOffscreenSceneTarget12 target,
        FrameWorldContext world,
        (Vector3 Right, Vector3 Up)? billboardBasis = null,
        float? animationTimeSeconds = null)
    {
        if (!WaterReflectionActive || _water is null ||
            !TryEnsureWaterReflectionTarget(target.Width, target.Height) ||
            _waterReflectionTarget is not { } reflectionTarget)
        {
            return false;
        }

        try
        {
            reflectionTarget.RestoreWaterOpaqueSnapshot(cmd);
            var reflectionClear = sceneSkyTransform.Apply(
                ResolveSceneAtmosphere(world, _gameHour, _showLighting).SkyHorizonColor);
            reflectionTarget.Bind(cmd, new Vortice.Mathematics.Color4(
                reflectionClear.X, reflectionClear.Y, reflectionClear.Z, 1f));
            // Mirror about the camera's horizontal plane. The sky viewProj is translation-free with
            // the dome at the origin, so a plain Z flip IS the reflection — identical to the live
            // route, no plane height enters, and the dome's CullMode.None makes the reversed winding
            // a non-issue.
            //
            // advanceCloudScroll stays false: this is the frame's SECOND sky draw and the scroll
            // integrates once per Render, so advancing here would drift the reflected clouds off
            // the sky's own.
            RenderSky(Matrix4x4.CreateScale(1f, 1f, -1f) * viewProjSky, Vector3.Zero, world, billboardBasis,
                animationTimeSeconds: animationTimeSeconds,
                skyColorTransform: sceneSkyTransform, advanceCloudScroll: false, waterReflection: true);
            // Bind only when THIS capture's copy actually recorded — a failed prepare would hand
            // water a never-written image.
            return reflectionTarget.TryPrepareWaterOpaqueSnapshot(cmd);
        }
        catch (Exception ex)
        {
            Log.Warn("WorldView3DControl: capture water reflection pass failed; " +
                     "falling back to the sky gradient: {0}", ex.Message);
            return false;
        }
        finally
        {
            // Restore the capture's own targets + viewport/scissor that the reflection target
            // overwrote. Rebind (not Bind) — clearing here would erase the sky just drawn.
            target.Rebind(cmd);
            cmd.RSSetViewport(new Vortice.Mathematics.Viewport(0, 0, target.Width, target.Height, 0f, 1f));
            cmd.RSSetScissorRect(target.Width, target.Height);
        }
    }

    /// <summary>
    ///     Allocates once and rewrites the capture target's single-sample HDR opaque snapshot
    ///     SRV. Captures execute serially and wait their frame fence, so the shared persistent slot can
    ///     safely be repointed when the offscreen target changes size or identity.
    /// </summary>
    private bool TryEnsureCaptureWaterOpaqueSnapshotSrv(GpuOffscreenSceneTarget12 target)
    {
        if (_gpu12 is null || _cbvSrvUavHeap12 is null ||
            !target.TryEnsureWaterOpaqueSnapshotResource() ||
            target.WaterOpaqueSnapshotResource is not { } snapshot)
        {
            return false;
        }

        var allocatedDescriptorThisAttempt = false;
        try
        {
            if (_captureWaterOpaqueSnapshotSrv is null)
            {
                _captureWaterOpaqueSnapshotSrv = _cbvSrvUavHeap12.AllocatePersistent();
                allocatedDescriptorThisAttempt = true;
            }

            var srvDesc = new Vortice.Direct3D12.ShaderResourceViewDescription
            {
                Format = GpuOffscreenSceneTarget12.ColorFormat,
                ViewDimension = Vortice.Direct3D12.ShaderResourceViewDimension.Texture2D,
                Shader4ComponentMapping = Vortice.Direct3D12.ShaderComponentMapping.Default,
                Texture2D = new Vortice.Direct3D12.Texture2DShaderResourceView
                {
                    MipLevels = 1,
                    MostDetailedMip = 0
                }
            };
            _gpu12.Device.CreateShaderResourceView(
                snapshot,
                srvDesc,
                _captureWaterOpaqueSnapshotSrv.Value.Cpu);
            return true;
        }
        catch (Exception ex)
        {
            if (allocatedDescriptorThisAttempt && _captureWaterOpaqueSnapshotSrv is { } allocation)
            {
                _cbvSrvUavHeap12.FreePersistent(allocation.BindlessIndex);
                _captureWaterOpaqueSnapshotSrv = null;
            }

            target.ReleaseDedicatedWaterOpaqueSnapshotResource();
            Log.Warn(
                "WorldView3DControl: water refraction snapshot SRV creation failed; using the RT-free fallback: {0}",
                ex.Message);
            return false;
        }
    }

    /// <summary>
    ///     Profiler hook: select the exterior worldspace whose EditorID matches <paramref name="name" />
    ///     (case-insensitive). Returns false when no worldspace matches. Setting the combo index drives the
    ///     normal selection path (cell load + camera framing).
    /// </summary>
    internal bool Profiler_TrySelectWorldspaceByName(string name)
    {
        if (_data is null || string.IsNullOrWhiteSpace(name)) return false;
        for (var i = 0; i < _data.Worldspaces.Count; i++)
        {
            if (string.Equals(_data.Worldspaces[i].EditorId, name, StringComparison.OrdinalIgnoreCase))
            {
                if (WorldspaceComboBox.SelectedIndex != i)
                {
                    WorldspaceComboBox.SelectedIndex = i;
                }

                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Profiler hook: force the active weather to the one whose EditorID matches
    ///     <paramref name="name" /> (case-insensitive), so the captured sky uses that weather's clouds/colors.
    ///     Returns false when no weather matches. Invalidates the sky-texture cache so the next frame re-resolves.
    /// </summary>
    internal bool Profiler_TrySelectWeatherByName(string name)
    {
        if (_data is null || string.IsNullOrWhiteSpace(name)) return false;
        foreach (var weather in _data.AllWeathers)
        {
            if (string.Equals(weather.EditorId, name, StringComparison.OrdinalIgnoreCase))
            {
                _weatherSelectionIsClimateDefault = false;
                _selectedWeather = weather;
                _skyTexKey = null; // force EnsureSkyTexturesResolved to rebuild for the new weather
                return true;
            }
        }

        return false;
    }

    /// <summary>Profiler hook: set the time-of-day (0..24) that drives the sun arc, daylight, and sky colors.</summary>
    internal void Profiler_SetGameHour(float hour) => _gameHour = hour;

    /// <summary>
    ///     Profiler hook: set the day of the lunar cycle that drives the moon phase + orbit position
    ///     (for headless night-sky captures used to calibrate the two-moon model against OpenMW).
    /// </summary>
    internal void Profiler_SetGameDay(float day) => _gameDay = day;

    /// <summary>
    ///     Renders one perspective frame (sky + terrain + references) from the current camera pose into the
    ///     offscreen target and returns its BGRA pixels (<paramref name="pixelWidth" />×<paramref name="pixelHeight" />,
    ///     tightly packed), or null when the D3D12 backend isn't ready. MUST be called on the UI thread; the
    ///     fence wait + readback run on a worker. Pause the live render loop (collapse the control) first so
    ///     the two don't share the command recorder, and let streaming settle so meshes/textures are resident.
    /// </summary>
    /// <param name="animationTimeSeconds">
    ///     Pinned renderer animation clock, or NULL (the default) to use the LIVE clock — the same
    ///     stopwatch every live frame reads. Pinning it froze every time-varying path in the scene
    ///     (water noise scroll above all) at a single phase, so a capture could not show anything
    ///     that ANIMATES, which is most of what "flickers" means. Determinism is opt-in now, not the
    ///     default: the capture has to be the live renderer first.
    /// </param>
    internal async Task<byte[]?> Profiler_CaptureSceneAsync(
        int pixelWidth,
        int pixelHeight,
        float? animationTimeSeconds = null)
    {
        // Mutual exclusion with the live loop for the WHOLE capture (the Export3D pattern —
        // see ExportPanel.RunProjectionExport): the capture shares the command recorder, upload
        // ring, and descriptor-heap frame regions with the per-frame loop. The profiler collapses
        // the view first, but visibility gating alone still left live-frame GPU work overlapping
        // capture recording/submission, and captures intermittently consumed STALE live-frame
        // water constants (the live scene-depth SRV index instead of the capture's → the
        // live-window-sized depth 'rectangle' / opaque-water capture artifacts, varying run to
        // run). Detach + drain the GPU before touching shared state; reattach only after the
        // readback fence wait completes on the worker.
        var renderLoopWasAttached = _renderLoopAttached;
        DetachRenderLoop();
        try
        {
            UpdateTextureMemoryAdmission(exactPass: true);
            _commandRecorder12?.WaitForGpuIdle();
            return await CaptureSceneCoreAsync(pixelWidth, pixelHeight, animationTimeSeconds);
        }
        finally
        {
            UpdateTextureMemoryAdmission();
            if (renderLoopWasAttached)
            {
                AttachRenderLoop();
            }
        }
    }

    /// <summary>
    ///     Reads, once and on the UI thread, everything the scene capture reads from the control's fields and
    ///     XAML (R1 cut C1), at the point it first needs the world. The placed-light count is the one the
    ///     last live frame's b3 bind selected: the capture logs it before its own bind replaces the list.
    /// </summary>
    private CaptureFrameInputs ReadCaptureFrameInputs() => new(
        World: ResolveFrameWorldContext(),
        Game: _data?.Game ?? Core.Games.BethesdaGame.Unknown,
        IsInterior: _selectedInterior is not null,
        HdrGuiActive: HdrGuiActive,
        CameraPosition: _camera.Position,
        CameraForward: _camera.Forward,
        CameraNearPlane: _camera.NearPlane,
        RenderDistance: _renderDistance,
        CellSize: _cellSize,
        ShowTerrain: _showTerrain,
        ShowReferences: _showReferences,
        ShowWater: _showWater,
        ShowSky: _showSky,
        ShowLighting: _showLighting,
        ShowShadows: _showShadows,
        WaterReflectionActive: WaterReflectionActive,
        WindStrength: _windStrength,
        WindClockSeconds: _windClockSeconds,
        GameHour: _gameHour,
        GameDay: _gameDay,
        ClimateTiming: _currentClimateTiming,
        PlacedLightCountAtEntry: _framePlacedLights.Count);

    private async Task<byte[]?> CaptureSceneCoreAsync(
        int pixelWidth,
        int pixelHeight,
        float? animationTimeSeconds)
    {
        Profiler_LastCaptureScenarioSnapshot = null;
        if (!CanRenderProjectionExport) return null; // D3D12 + scene renderers ready
        if (pixelWidth <= 0 || pixelHeight <= 0) return null;
        if (animationTimeSeconds is { } requestedClock)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(requestedClock);
        }

        if (animationTimeSeconds is { } finiteClock && !float.IsFinite(finiteClock))
        {
            throw new ArgumentOutOfRangeException(
                nameof(animationTimeSeconds), animationTimeSeconds, "Animation time must be finite.");
        }

        // This is a RAW capture primitive with no internal settle gate — the caller owns letting
        // streaming quiesce (time-boxed) first. Surface the contract violation instead of silently
        // baking withheld/placeholder content into the frame.
        if (!Profiler_IsReferenceStreamingQuiesced)
        {
            Log.Warn("Profiler_CaptureSceneAsync: reference streaming has NOT quiesced — " +
                     "the capture may contain withheld submeshes / placeholder textures.");
        }

        if (InheritedStateTrace.IsEnabled)
        {
            TraceInheritedState(InheritedStateTracePass.Capture, InheritedStateTracePhase.Enter);
        }

        var w = Math.Clamp(pixelWidth, 1, PerspectiveCaptureMaxDimension);
        var h = Math.Clamp(pixelHeight, 1, PerspectiveCaptureMaxDimension);

        GpuOffscreenSceneTarget12 target;
        try
        {
            if (_export3DTarget is null || _export3DTargetW != w || _export3DTargetH != h)
            {
                _export3DTarget?.Dispose();
                _export3DTarget = new GpuOffscreenSceneTarget12(_gpu12!, w, h);
                _export3DTargetW = w;
                _export3DTargetH = h;
            }

            target = _export3DTarget;
        }
        catch (Exception ex)
        {
            Log.Warn("WorldView3DControl: scene-capture target alloc failed: {0}", ex.Message);
            DisposeExport3DTarget();
            return null;
        }

        // Everything the prime and real passes read from the control's fields and XAML, read once here,
        // where the capture first needs the world (R1 C1). What the capture writes before it reads it
        // stays a field read: the camera far plane, the frame clock, the tonemap telemetry, the capture
        // SRV slots and reflection flags, and the values every b3 bind and shadow pass publish.
        var captureInputs = ReadCaptureFrameInputs();

        // Profiler camera poses can cross an XCWT boundary without rebuilding the world grid.
        // Select the camera CELL's WATR before drawing and before capture telemetry snapshots it.
        RefreshWaterAppearanceForCurrentCell(captureInputs.World);

        // EXACTLY the live frame's tonemap, adaptation included. This used to force AdaptFactor=1
        // so repeated captures were byte-comparable, but that is a different exposure operator from
        // the one on screen: the engine tonemap divides by a running adapted average, so pinning it
        // changes every pixel and makes capture-vs-live brightness incomparable.
        var captureFrameStart = Stopwatch.GetTimestamp();
        var captureDeltaSeconds = (float)Stopwatch
            .GetElapsedTime(_lastFrameStartTimestamp, captureFrameStart).TotalSeconds;
        _lastFrameStartTimestamp = captureFrameStart;
        var tonemap = GpuTonemapSettings.ResolvePerFrameAdaptation(
            ResolveTonemapSettings(captureInputs.World), captureDeltaSeconds);
        var weatherImageSpaceEvaluation = _weatherImageSpaceEvaluation;
        target.TonemapSettings = tonemap;
        var sceneSunlightScale = GpuTonemapSettings.ResolveSceneSunlightScale(
            tonemap,
            captureInputs.Game,
            captureInputs.HdrGuiActive && Environment.GetEnvironmentVariable("FALLOUT_VIEWER_HDR") != "0",
            isInterior: captureInputs.IsInterior);
        var sceneSkyTransform = GpuTonemapSettings.ResolveSceneSkyColorTransform(
            tonemap,
            captureInputs.Game,
            captureInputs.HdrGuiActive && Environment.GetEnvironmentVariable("FALLOUT_VIEWER_HDR") != "0",
            isInterior: captureInputs.IsInterior);

        // Perspective view-projection from the current camera pose. CAMERA-RELATIVE, exactly as the
        // live frame builds it (WorldView3DControl.Frame.cs): scene geometry projects through a view
        // matrix relative to a snapped render origin that the vertex shaders subtract, the cull
        // frustum stays absolute (its geometry is absolute world space), and the sky dome uses the
        // translation-free view because it is camera-centred.
        //
        // The capture used to render ABSOLUTE while the live view rendered camera-relative. That is
        // not a harmless difference: the absolute path is the one whose float32 precision collapses
        // far from the origin — it is the reason camera-relative exists — so a capture taken at
        // 50-80k world units was exercising a different, worse renderer than the view it was meant
        // to reproduce. Coordinates handed over for headless debugging have to drive the same code.
        var aspect = w / (float)h;
        _camera.FarPlane = captureInputs.RenderDistance * 2f + MathF.Abs(captureInputs.CameraPosition.Z)
                                                      + 2f * captureInputs.CellSize;
        // The Fallout 76 ground grids (FO76-CLIPMAP-DRAW design 4.1): the capture draws the set and textures the last
        // live frame left, with the far plane over their reach for the capture's own camera, so it shows what the live
        // view shows. It never refills them: no command list is open here, and the capture gate has already waited for
        // the levels pending at this camera. False for every other game (no grids) and after a projection-mode frame.
        var captureClipmapDrawn = Core.WorldData.TerrainClipmap.TerrainClipmapViewPolicy.CaptureDrawsClipmap(
            captureInputs.ShowTerrain, _terrainClipmap?.IsLoaded == true, _terrainClipmapLiveFrameDrawn);
        if (captureClipmapDrawn)
        {
            _camera.FarPlane = Core.WorldData.TerrainClipmap.TerrainClipmapViewPolicy.PerspectiveFarPlane(
                captureInputs.RenderDistance, captureInputs.CameraPosition.Z, captureInputs.CellSize,
                _terrainClipmap!.ReachFor(
                    new Vector2(captureInputs.CameraPosition.X, captureInputs.CameraPosition.Y)));
        }

        var proj = _camera.GetProjectionMatrix(aspect);
        var viewProjAbsolute = _camera.GetViewMatrix() * proj;
        var captureCameraRelative = CameraRelativeSceneRendering;
        var captureRenderOrigin = captureCameraRelative
            ? SnapToRenderOriginGrid(captureInputs.CameraPosition)
            : Vector3.Zero;
        var viewProj = captureCameraRelative
            ? _camera.GetViewMatrixRelativeTo(captureRenderOrigin) * proj
            : viewProjAbsolute;
        var viewProjSky = _camera.GetViewMatrixCameraRelative() * proj;
        var cylinder = new VisibilityCylinder(captureInputs.CameraPosition, captureInputs.RenderDistance);
        // Snapshot the same parent layer gates the live frame uses. The capture records synchronously
        // on the UI thread, but naming these once keeps every dependent pass (depth, transparency,
        // telemetry and settle state included) on the same visibility decision.
        var captureTerrainEnabled = captureInputs.ShowTerrain && _terrain is not null;
        var captureReferencesEnabled = captureInputs.ShowReferences && _references is not null;
        var captureWaterEnabled = captureInputs.ShowWater && _water is not null;

        // One capture clock owns every time-varying reference path. The live settle loop intentionally
        // keeps running at wall-clock speed; only the prime/readback frames are pinned so repeated
        // captures remain byte-comparable regardless of load and streaming duration.
        var weatherTransition = ResolveSelectedWeatherTransition(captureInputs.World);
        var splineWeatherWind = Fo4BendableSplineWind.ResolveWeather(
            weatherTransition.CurrentWeather?.Data,
            weatherTransition.OutgoingWeather?.Data,
            weatherTransition.CurrentWeatherWeight,
            captureInputs.IsInterior,
            WindDirection);
        var effectiveWind = captureInputs.WindStrength ?? splineWeatherWind.NormalizedSpeed;
        _references?.SetWindProfile(Core.Formats.SpeedTree.SpeedTreeWindProfile.For(captureInputs.Game));
        // Live wind clock unless the caller pinned the animation clock (see the parameter docs).
        if (animationTimeSeconds is { } pinnedWind)
        {
            _references?.SetWindForCapture(
                splineWeatherWind.Direction,
                effectiveWind,
                pinnedWind,
                splineWeatherWind.NormalizedTurbulence);
        }
        else
        {
            _references?.SetWind(
                splineWeatherWind.Direction,
                effectiveWind,
                captureInputs.WindClockSeconds,
                splineWeatherWind.NormalizedTurbulence);
        }

        // Diagnostic: log the resolved atmosphere so a wrong sky COLOR can be told apart from a wrong
        // time-band (climate timing). A noon Mojave sky should be blue-ish (skyTop ≈ low-R/high-B) with the
        // sun high (sunDir.Z ≈ 1) and full daylight; red skyTop / low sun ⇒ off time-band or red data.
        var activeWeather = weatherTransition.CurrentWeather;
        var atmo = ResolveSceneAtmosphere(captureInputs.World, captureInputs.GameHour, lightingEnabled: true);
        var moonProfile = MoonProfile;
        var masserSpeed = GmstFloat("fMasserSpeed");
        var secundaSpeed = GmstFloat("fSecundaSpeed");
        var masserDirection = moonProfile.HasMoon
            ? moonProfile.Direction(false, captureInputs.GameHour, captureInputs.GameDay, captureInputs.ClimateTiming,
                masserSpeed, GmstFloat("fMasserZOffset"))
            : Vector3.Zero;
        var masserFade = moonProfile.UsesRotatedArm
            ? moonProfile.RotatedArmDiscFade(false, captureInputs.GameHour, captureInputs.GameDay, masserSpeed,
                GmstFloat("fMasserAngleFadeStart"), GmstFloat("fMasserAngleFadeEnd"))
            : ResolveMoonDiscFade(captureInputs.GameHour, captureInputs.ClimateTiming, atmo.SunIntensity);
        var secundaDirection = moonProfile.HasSecondMoon
            ? moonProfile.Direction(true, captureInputs.GameHour, captureInputs.GameDay, captureInputs.ClimateTiming,
                secundaSpeed, GmstFloat("fSecundaZOffset"))
            : Vector3.Zero;
        float secundaFade;
        if (!moonProfile.HasSecondMoon)
        {
            secundaFade = 0f;
        }
        else if (moonProfile.UsesRotatedArm)
        {
            secundaFade = moonProfile.RotatedArmDiscFade(
                true, captureInputs.GameHour, captureInputs.GameDay, secundaSpeed,
                GmstFloat("fSecundaAngleFadeStart"), GmstFloat("fSecundaAngleFadeEnd"));
        }
        else
        {
            secundaFade = Math.Clamp(1f - (atmo.SunIntensity * 1.4f), 0f, 1f);
        }

        // NAM3 is RGBX; moon path/controller state supplies visibility, not the retained padding byte.
        var masserDrawAlpha = atmo.MoonDiscDrawAlpha(masserFade);
        var secundaDrawAlpha = atmo.MoonDiscDrawAlpha(secundaFade);
        var skyBand = CaptureWeatherBand(activeWeather);
        var cloudSourceIndices = WorldViewCaptureTelemetry.CaptureCloudSourceIndices(activeWeather);
        Log.Info(string.Create(CultureInfo.InvariantCulture,
            $"[Capture] atmo hour={captureInputs.GameHour:0.0} weather={activeWeather?.EditorId ?? "(none)"} " +
            $"outgoing={weatherTransition.OutgoingWeather?.EditorId ?? "(none)"} currentWeight={weatherTransition.CurrentWeatherWeight:0.###} timing={captureInputs.ClimateTiming} " +
            $"bands={skyBand.From}->{skyBand.To}@{skyBand.ToWeight:0.000} clouds=[{string.Join(",", cloudSourceIndices)}] " +
            $"skyTop=({atmo.SkyTopColor.X:0.00},{atmo.SkyTopColor.Y:0.00},{atmo.SkyTopColor.Z:0.00}) " +
            $"skyHorizon=({atmo.SkyHorizonColor.X:0.00},{atmo.SkyHorizonColor.Y:0.00},{atmo.SkyHorizonColor.Z:0.00}) " +
            $"sunLightDir=({atmo.SunWorldDirection.X:0.00},{atmo.SunWorldDirection.Y:0.00},{atmo.SunWorldDirection.Z:0.00}) " +
            $"sunBillboardDir=({atmo.SunBillboardDirection.X:0.00},{atmo.SunBillboardDirection.Y:0.00},{atmo.SunBillboardDirection.Z:0.00}) dayIntensity={atmo.SunIntensity:0.00} " +
            $"moonDir=({masserDirection.X:0.00},{masserDirection.Y:0.00},{masserDirection.Z:0.00}) " +
            $"moonPathFade={masserFade:0.00} moonAlpha={masserDrawAlpha:0.00} " +
            $"moonFrac={(_data?.MoonPrimaryHalfSizeFraction?.ToString("0.000") ?? "null")}/{(_data?.MoonSecondaryHalfSizeFraction?.ToString("0.000") ?? "null")} " +
            $"profileFrac={MoonProfile.PrimaryHalfSizeFraction:0.000}/{MoonProfile.SecondaryHalfSizeFraction:0.000} game={_data?.Game} " +
            $"tonemap={tonemap.Mode}/bloom:{tonemap.BloomEnabled}/target:{tonemap.TargetLum:0.000}/contrast:{tonemap.Contrast:0.000}/brightness:{tonemap.Brightness:0.000}/sunScale:{sceneSunlightScale:0.000}/skyTransform:{sceneSkyTransform.Scale:0.000}x+{sceneSkyTransform.Bias:0.000} " +
            $"weatherIMAD={_weatherImageSpaceTelemetry} " +
            // Placed lights had no user-visible surface at all (HUD or capture line) — a zero here
            // was indistinguishable from "the feature works but is subtle", which is what made an
            // interior-lighting report take a full investigation to localize.
            $"placedLights={captureInputs.PlacedLightCountAtEntry}" +
            $"{(captureReferencesEnabled && _references!.LastStats.ReferenceFnvActiveAdtBaseFallbackReason is { } adtReason ? $"/adt:{adtReason}" : string.Empty)}"));

        _captureWaterReflectionBound = false;
        ulong fenceValue;
        var recorder = _commandRecorder12!;
        // Same per-frame routing decision as the live loop (Frame.cs), made from the CAPTURE's own
        // state — never inherited from whatever the last live frame set. Without this, a capture
        // after a live FNV water frame rebuilt its batches under a stale-true flag and rendered a
        // hybrid that was neither the stream nor the legacy order (depth-writing blends demoted to
        // no-z-write, after water) — in the very instrument used to verify those orderings.
        var captureStreamTransparency =
            Core.Formats.Nif.Rendering.D3D12.ReferenceRenderer12.UnifiedTransparencyEnabled &&
            captureWaterEnabled && captureReferencesEnabled &&
            _water!.CanStreamTransparency(cylinder);
        _references?.SetTransparencyStreamActive(captureStreamTransparency);
        // Persistent descriptors are allocated/repointed once before the optional PRIME/real pair.
        // The prime command list can still be in flight while the real list is recorded, so rewriting
        // either shader-visible slot inside the loop would race the first submission.
        var captureDepthAvailable =
            (captureReferencesEnabled || captureWaterEnabled) &&
            TryEnsureCaptureDepthSrv(target, requireSnapshotCopy: captureStreamTransparency);
        var captureDepthIndex = captureDepthAvailable
            ? _captureDepthSrv!.Value.BindlessIndex
            : NoDepthSrv;
        var captureReferencesUseDepth = captureReferencesEnabled && captureDepthAvailable;
        var captureWaterUsesDepth = captureWaterEnabled && captureDepthAvailable;
        _references?.SetSceneDepth(
            captureReferencesUseDepth ? captureDepthIndex : NoDepthSrv,
            captureInputs.CameraNearPlane,
            _camera.FarPlane,
            _captureDepthSampleCount);
        _water?.SetSceneDepth(
            captureWaterUsesDepth ? captureDepthIndex : NoDepthSrv,
            captureInputs.CameraNearPlane,
            _camera.FarPlane,
            _captureDepthSampleCount);
        var captureWaterOpaqueSnapshotSrvReady = false;
        if (captureWaterEnabled)
        {
            var initialWaterOpaqueSceneSnapshotRequest = _water!.TryRequestWaterOpaqueSceneSnapshot(
                cylinder,
                isPerspectiveProjection: true);
            captureWaterOpaqueSnapshotSrvReady = initialWaterOpaqueSceneSnapshotRequest &&
                                                 TryEnsureCaptureWaterOpaqueSnapshotSrv(target);
            _water.SetWaterOpaqueSceneSnapshot(null, 0, 0);
            // Clear the LIVE window's planar-reflection binding: its bindless index and the scene
            // dimensions the shader divides by are set by the live frame path, so an in-app capture
            // would otherwise sample the live window's mirrored sky at the live window's scale (and
            // a dangling descriptor if that target was re-created since). The capture renders its
            // OWN reflection below, at its own dimensions — a capture must not be a different
            // renderer from the one it is used to debug.
            _water.SetWaterReflection(null, 0, 0);
            _captureWaterReflectionScene = false;
        }

        // Sun shadows in captures: the shadow map is rendered at the END of a frame and sampled by
        // the NEXT one (ShadowMapRenderer12's replay-this-frame/sample-next-frame contract), and the
        // profiler typically sets the hour right before capturing — so a single one-shot frame would
        // sample a stale (wrong-sun) or empty map. Coherent primes refit the whole current ladder,
        // retrying boundedly if the captured prefixes became stale or replay did not complete.
        // Only the real frame resolves tonemapping/readback; primes never advance exposure history.
        var captureShadows = ShadowsEnvEnabled && captureInputs.ShowShadows && captureInputs.ShowLighting &&
                             !captureInputs.IsInterior && captureReferencesEnabled;
        var coherentShadowPrime = !string.Equals(
            EnvironmentVariables.Get(EnvironmentVariables.Viewer.CaptureShadowPriming),
            "legacy", StringComparison.OrdinalIgnoreCase);
        var fingerprintShadows = EnvironmentVariables.IsEnabled(EnvironmentVariables.Viewer.CaptureShadowFingerprint);
        var deferFirstPrime = EnvironmentVariables.IsEnabled(EnvironmentVariables.Viewer.CaptureShadowDeferFirstPrime);
        var primeAttempts = 0;
        var shadowPrimeReady = !captureShadows;
        ShadowContentKey? shadowPrimeContent = null;
        while (true)
        {
            var isPrime = !shadowPrimeReady;
            if (isPrime) primeAttempts++;
            var forceCurrentShadowLadder = isPrime && coherentShadowPrime;
            Vector3? captureArmedSunDirection = null;
            // Delimit the saved color pass from live/prime draws in per-reference diagnostics.
            RendererProfilerTrace.Event("capture-scene-pass", new Dictionary<string, object?>
            {
                ["phase"] = isPrime ? "prime" : "real",
                ["primeAttempt"] = primeAttempts
            });
            recorder.BeginFrame();
            var cmd = recorder.CommandList;
            var captureShadowRingReserved = false;
            var captureWaterOpaqueSceneSnapshotPrepared = false;
            var captureWaterTransparencyPartitioned = false;
            var captureDepthSampled = false;
            var sampledDepthState = Vortice.Direct3D12.ResourceStates.DepthRead |
                                    Vortice.Direct3D12.ResourceStates.PixelShaderResource;
            try
            {
                _deletionQueue12!.Tick();
                _gpu12!.VideoMemory.Tick();
                _ringBuffer12!.ResetFrame(recorder.FrameIndex);
                _cbvSrvUavHeap12!.BeginFrame(recorder.FrameIndex);
                _gpu12!.PumpDebugMessages();

                cmd.SetDescriptorHeaps(1, new[] { _cbvSrvUavHeap12.Heap });
                cmd.SetGraphicsRootSignature(_rootSignature12!.RootSignature);

                if (captureShadows)
                {
                    if (!_ringBuffer12!.TryReserveTail(CaptureShadowPrimingPolicy.RingReservationBytes))
                    {
                        throw new InvalidOperationException(
                            $"The capture ring cannot reserve {CaptureShadowPrimingPolicy.RingReservationBytes} bytes " +
                            "for the sun-shadow pass.");
                    }

                    captureShadowRingReserved = true;
                    _shadowMap ??= new Core.Formats.Nif.Rendering.D3D12.ShadowMapRenderer12(
                        _gpu12!, _cbvSrvUavHeap12!);
                    // Legacy is a same-binary diagnostic control, including its old arm-before-sun
                    // resolve order. Coherent capture arms below, after resolving the requested sun.
                    if (!coherentShadowPrime) ArmCaptureSunShadows();
                }
                else
                {
                    _references?.DisarmShadowCapture();
                }

                // Protect the water pass's ring budget (stacked on any shadow reservation) so a dense
                // whole-map capture cannot let the reference draws starve water and drop the surface from
                // the exported image — the capture analogue of the live-frame flicker. Handed back to
                // water immediately before it draws (below).
                var captureWaterRingReserved = captureWaterEnabled &&
                                               _ringBuffer12!.TryReserveTail(WaterPassRingReservationBytes);

                // Live-frame atmosphere (perspective defaults: fog + lighting on, no ortho overrides).
                BindAtmosphereConstants(
                    cmd, recorder.FrameIndex, captureInputs.World, cameraRelative: captureCameraRelative,
                    cameraOriginOverride: captureCameraRelative ? captureRenderOrigin : null,
                    lightVisibility: cylinder, tonemapOverride: tonemap,
                    lightViewProjection: viewProj,
                    lightViewportWidth: target.Width,
                    lightViewportHeight: target.Height);
                if (captureShadows)
                {
                    if (coherentShadowPrime)
                    {
                        ArmCaptureSunShadows();
                        captureArmedSunDirection = _lastResolvedSunDirection;
                    }

                    if (!isPrime)
                    {
                        EmitCaptureShadowSampleTelemetry(
                            "real-color-bind", primeAttempts, captureRenderOrigin, _lastBoundShadowConstants);
                    }
                }

                target.Bind(cmd);

                // Sky FIRST (gradient + sun/moon billboards), then the scene over it — same order as the live
                // frame. EnsureSkyTexturesResolved (inside RenderSky) uploads the climate/weather textures on
                // this open command list.
                // Scene-mirror planning — SAME rule as the live frame (Frame.cs): Oblivion + the
                // Water Reflections toggle + a dominant visible plane below the camera ⇒ the
                // reflection carries mirrored SCENE content rendered AFTER the opaque passes;
                // otherwise the sky-only capture reflection below runs.
                var captureSceneMirrorPlanned = false;
                var captureMirrorPlaneHeight = 0f;
                if (captureInputs.ShowSky && captureInputs.WaterReflectionActive && captureInputs.ShowWater &&
                    captureInputs.Game == Core.Games.BethesdaGame.Oblivion &&
                    _water is not null && _water.AllowsProjectiveSceneReflection &&
                    _references is not null && !captureInputs.IsInterior &&
                    _water.TryGetDominantVisibleWaterPlaneHeight(
                        cylinder, captureInputs.CameraPosition.Z, out captureMirrorPlaneHeight) &&
                    TryEnsureWaterReflectionTarget(target.Width, target.Height, sceneContent: true))
                {
                    captureSceneMirrorPlanned = true;
                    _references.ArmMirrorCapture();
                }

                if (captureInputs.ShowSky)
                {
                    // Sky ALWAYS uses the translation-free view (same rule as the live frame): the dome is
                    // camera-centred, so its only correct frame is one with the camera at the origin.
                    RenderSky(viewProjSky, Vector3.Zero, captureInputs.World,
                        animationTimeSeconds: animationTimeSeconds,
                        skyColorTransform: sceneSkyTransform);
                    // …then the water's planar sky reflection, exactly as the live frame does it
                    // (WorldView3DControl.Frame.cs). This is a CAPTURE-owned pass at the capture's
                    // own dimensions, so the water shader's screen-UV lookup divides by the same
                    // extent it rasterized into. Without it a capture silently fell back to the
                    // 2-row gradient stand-in, which made every reflection report unreproducible
                    // from the coordinates that reported it. Skipped when the scene mirror below
                    // will overwrite the target with mirrored scene content anyway.
                    _captureWaterReflectionBound = !captureSceneMirrorPlanned &&
                                                   TryRenderCaptureWaterReflection(cmd, viewProjSky, sceneSkyTransform,
                                                       target, captureInputs.World,
                                                       animationTimeSeconds: animationTimeSeconds);
                }

                // As the live frame (FO76-CLIPMAP-DRAW design 4.1, R2-30): the grids stand in for the near terrain when
                // the capture draws them, cut with the capture's own camera, aspect and far plane into its own list.
                if (captureTerrainEnabled)
                {
                    if (captureClipmapDrawn)
                    {
                        _terrainClipmap!.RenderCapture(viewProj, captureRenderOrigin, _camera, aspect,
                            _camera.FarPlane, profilerCapture: true);
                    }
                    else
                    {
                        _terrain!.Render(viewProj, cylinder, captureRenderOrigin);
                    }
                }

                // Defer blended reference submeshes until after water so water never paints over them
                // (mirrors the live frame / 3D export). cullViewProj == viewProj (absolute coords).
                if (captureReferencesEnabled)
                {
                    _references!.Render(
                        viewProj, cylinder, deferBlended: true, cullViewProj: viewProjAbsolute,
                        renderOrigin: captureRenderOrigin,
                        cameraPosition: captureInputs.CameraPosition, cameraForward: captureInputs.CameraForward);
                }

                // ── CAPTURE SCENE MIRROR ── same sequence as the live frame's block, with the
                // capture's own matrices, render origin, and target dimensions.
                Matrix4x4? captureSceneMirrorMatrix = null;
                if (captureSceneMirrorPlanned && _waterReflectionTarget is { } captureMirrorTarget)
                {
                    var captureMainAtmosphereCb = _lastAtmosphereCbGpuAddress;
                    var captureMainPointLightTiles = _lastPointLightTilesGpuAddress;
                    try
                    {
                        var mirrorPlaneRel = captureMirrorPlaneHeight - captureRenderOrigin.Z;
                        var captureMirrorViewProj =
                            Matrix4x4.CreateReflection(
                                new System.Numerics.Plane(0f, 0f, 1f, -mirrorPlaneRel))
                            * viewProj;

                        captureMirrorTarget.RestoreWaterOpaqueSnapshot(cmd);
                        var mirrorClear = sceneSkyTransform.Apply(ResolveSceneAtmosphere(
                            captureInputs.World, captureInputs.GameHour, captureInputs.ShowLighting).SkyHorizonColor);
                        captureMirrorTarget.Bind(cmd, new Vortice.Mathematics.Color4(
                            mirrorClear.X, mirrorClear.Y, mirrorClear.Z, 1f));
                        var mirroredCameraAbs = new Vector3(
                            captureInputs.CameraPosition.X, captureInputs.CameraPosition.Y,
                            (2f * captureMirrorPlaneHeight) - captureInputs.CameraPosition.Z);
                        BindAtmosphereConstants(
                            cmd, recorder.FrameIndex, captureInputs.World, cameraRelative: captureCameraRelative,
                            shadingCameraPosOverride: captureCameraRelative
                                ? mirroredCameraAbs - captureRenderOrigin
                                : mirroredCameraAbs,
                            cameraOriginOverride: captureCameraRelative ? captureRenderOrigin : null,
                            lightVisibility: cylinder, tonemapOverride: tonemap,
                            clipPlane: new Vector4(0f, 0f, 1f, -mirrorPlaneRel),
                            lightViewProjection: captureMirrorViewProj,
                            lightViewportWidth: captureMirrorTarget.Width,
                            lightViewportHeight: captureMirrorTarget.Height);
                        RenderSky(Matrix4x4.CreateScale(1f, 1f, -1f) * viewProjSky, Vector3.Zero, captureInputs.World,
                            animationTimeSeconds: animationTimeSeconds,
                            skyColorTransform: sceneSkyTransform, advanceCloudScroll: false, waterReflection: true);
                        if (captureTerrainEnabled && captureClipmapDrawn)
                        {
                            _terrainClipmap!.RenderMirror(captureMirrorViewProj, captureRenderOrigin, _camera,
                                captureMirrorPlaneHeight,
                                captureMirrorTarget.Width / (float)captureMirrorTarget.Height, _camera.FarPlane);
                        }
                        else if (captureTerrainEnabled)
                        {
                            _terrain!.RenderMirror(captureMirrorViewProj, cylinder);
                        }

                        _references?.RenderMirrorColor(captureMirrorViewProj);
                        _captureWaterReflectionBound =
                            captureMirrorTarget.TryPrepareWaterOpaqueSnapshot(cmd);
                        if (_captureWaterReflectionBound)
                        {
                            captureSceneMirrorMatrix = captureMirrorViewProj;
                            _captureWaterReflectionScene = true;
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Warn("Capture scene-mirror pass failed; sky-gradient fallback: {0}",
                            ex.Message);
                    }
                    finally
                    {
                        _references?.DisarmMirrorCapture();
                        target.Rebind(cmd);
                        cmd.RSSetViewport(0, 0, target.Width, target.Height);
                        cmd.RSSetScissorRect(target.Width, target.Height);
                        cmd.SetGraphicsRootConstantBufferView(
                            GpuRootSignature12.Slots.AtmosphereCbv, captureMainAtmosphereCb);
                        cmd.SetGraphicsRootShaderResourceView(
                            (uint)GpuRootSignature12.Slots.PointLightTilesSrv,
                            captureMainPointLightTiles);
                    }
                }

                _water?.SetWaterReflection(
                    _captureWaterReflectionBound ? _waterReflectionSrv!.Value.BindlessIndex : null,
                    (uint)target.Width,
                    (uint)target.Height,
                    captureSceneMirrorMatrix);
                // Water is a sibling of Meshes in the live visibility model. Keep handing it already-
                // discovered placed-NIF planes even while Meshes is hidden; requiring the reference
                // parent here would make the capture diverge from Frame.cs and hide real water.
                if (captureWaterEnabled && _references is not null)
                {
                    _water!.SetNifWaterPlanes(_references.NifWaterPlanes);
                }

                // Opaque depth is complete: record the single-sample post-opaque depth copy the
                // capture depth SRV points at (MAX resolve on MSAA targets, plain copy on 1x in
                // stream mode; no-op on the legacy 1x/multisampled-fallback bindings).
                // Must precede every depth consumer — WATER001's in-shader taps included.
                if ((captureWaterUsesDepth || captureReferencesUseDepth) &&
                    _captureDepthSampleCount == 1)
                {
                    target.TryRecordDepthMaxResolve(cmd);
                }

                // As in the live frame: the placed decals lie on the finished opaque surfaces.
                if (captureReferencesUseDepth && _references!.CollectPlacedDecals(cylinder))
                {
                    target.BindColorReadOnlyDepth(cmd);
                    cmd.ResourceBarrierTransition(target.DepthResource,
                        Vortice.Direct3D12.ResourceStates.DepthWrite,
                        sampledDepthState);
                    captureDepthSampled = true;
                    _references.RenderPlacedDecals();
                    target.BindColorOnly(cmd);
                    cmd.ResourceBarrierTransition(target.DepthResource,
                        sampledDepthState,
                        Vortice.Direct3D12.ResourceStates.DepthWrite);
                    captureDepthSampled = false;
                    target.Rebind(cmd);
                }

                if (captureStreamTransparency)
                {
                    // ── UNIFIED TRANSPARENCY STREAM (capture) ──────────────────────────────────
                    // Mirrors the live branch in Frame.cs: blended references and FNV water merge
                    // into one back-to-front pass; the live DSV stays WRITABLE throughout and
                    // water/effects sample the post-opaque depth copy recorded above. Without this
                    // branch a "stream on" capture rendered the legacy split — the A/B instrument
                    // could never show the stream it claimed to verify.
                    var waterOpaqueSceneSnapshotRequested = _water!.TryRequestWaterOpaqueSceneSnapshot(
                        cylinder,
                        isPerspectiveProjection: true);
                    if (waterOpaqueSceneSnapshotRequested &&
                        captureWaterOpaqueSnapshotSrvReady &&
                        target.TryPrepareWaterOpaqueSnapshot(cmd))
                    {
                        captureWaterOpaqueSceneSnapshotPrepared = true;
                        _water.SetWaterOpaqueSceneSnapshot(
                            _captureWaterOpaqueSnapshotSrv!.Value.BindlessIndex,
                            checked((uint)target.Width),
                            checked((uint)target.Height));
                    }
                    else
                    {
                        _water.SetWaterOpaqueSceneSnapshot(null, 0, 0);
                    }

                    // Reservation HANDOFF, not release: the blended capacity plan inside
                    // RenderBlendedDeferredUnified must not see the water budget as free ring
                    // space (the dense-capture analogue of the live ring-starvation flicker). The
                    // water renderer opens the tail lazily before its first batch draws.
                    if (captureWaterRingReserved)
                    {
                        _water.DeferStreamTailReservationRelease(WaterPassRingReservationBytes);
#pragma warning disable S1854 // release-once latch: kept accurate so a later-added consumer cannot double-release the ring reservation
                        captureWaterRingReserved = false;
#pragma warning restore S1854
                    }

                    // Same submerged-first partition as the live stream route (see
                    // WorldView3DControl.Frame.cs): a capture that ordered translucent geometry
                    // around water differently from the live frame would misreport the very bug it
                    // is used to verify.
                    var captureWaterProbe =
                        captureWaterEnabled && captureReferencesEnabled &&
                        _water!.HasVisibleWaterToPartition(cylinder)
                            ? _water
                            : null;
                    if (captureWaterProbe is not null)
                    {
                        _references!.RenderBlendedDeferredBelowWater(
                            captureWaterProbe, captureInputs.CameraPosition.Z);
#pragma warning disable S1854 // partition latch: the stream branch completes the at-or-above half inside RenderBlendedDeferredUnified, but the flag stays accurate so a later-added post-branch consumer cannot double-blend the submerged partition
                        captureWaterTransparencyPartitioned = true;
#pragma warning restore S1854
                    }

                    _water.PrepareTransparencyStream(
                        viewProj, cylinder, captureRenderOrigin, isPerspectiveProjection: true,
                        animationTimeSeconds);
                    if (_waterStreamInterleave?.Water != _water)
                    {
                        _waterStreamInterleave = new WaterStreamInterleave(_water);
                    }

                    _references!.RenderBlendedDeferredUnified(
                        _waterStreamInterleave, captureWaterProbe, captureInputs.CameraPosition.Z,
                        _water.StreamMaxQueuedSurfaceHeight);
                    _water.DrainAllTransparency();
                    // Mirrors the live host (see WorldView3DControl.Frame.cs): draws wholly above
                    // every queued surface issue after the final water drain, or the camera-cell
                    // quad composites over them. A capture that ordered this differently from the
                    // live frame would misreport the very bug it verifies.
                    if (captureWaterProbe is not null)
                    {
                        _references!.RenderBlendedDeferredAboveAllWater(
                            captureWaterProbe, captureInputs.CameraPosition.Z, _water.StreamMaxQueuedSurfaceHeight);
                    }

                    _water.FinishTransparencyStream();

                    _water.SetWaterOpaqueSceneSnapshot(null, 0, 0);
                    if (captureWaterOpaqueSceneSnapshotPrepared)
                    {
                        target.RestoreWaterOpaqueSnapshot(cmd);
                        captureWaterOpaqueSceneSnapshotPrepared = false;
                    }
                }
                else
                {
                    if (captureWaterEnabled)
                    {
                        // Mirrors the live route exactly (see WorldView3DControl.Frame.cs): the below-water
                        // split is independent of the WATER001 snapshot decision, because water writes no
                        // depth and ordering is the only thing keeping submerged decals under the surface.
                        // A capture that partitioned differently from the live frame would misreport the
                        // very bug it is used to verify.
                        if (captureReferencesEnabled && _water!.HasVisibleWaterToPartition(cylinder))
                        {
                            _references!.RenderBlendedDeferredBelowWater(_water, captureInputs.CameraPosition.Z);
                            captureWaterTransparencyPartitioned = true;
                        }

                        // Re-arm each pass: Render consumes the preflight and one-shot descriptor. NIF
                        // planes always remain on WATER003; the contract inspects generated CELL water.
                        var waterOpaqueSceneSnapshotRequested = _water!.TryRequestWaterOpaqueSceneSnapshot(
                            cylinder,
                            isPerspectiveProjection: true);
                        if (waterOpaqueSceneSnapshotRequested &&
                            captureWaterOpaqueSnapshotSrvReady &&
                            target.TryPrepareWaterOpaqueSnapshot(cmd))
                        {
                            captureWaterOpaqueSceneSnapshotPrepared = true;
                            _water.SetWaterOpaqueSceneSnapshot(
                                _captureWaterOpaqueSnapshotSrv!.Value.BindlessIndex,
                                checked((uint)target.Width),
                                checked((uint)target.Height));
                        }
                        else
                        {
                            _water.SetWaterOpaqueSceneSnapshot(null, 0, 0);
                        }
                    }

                    if (captureWaterUsesDepth)
                    {
                        // Read-only DSV + depth-as-SRV, mirroring the live path: the water
                        // depth-sample PSOs keep the hardware GreaterEqual test for antialiased
                        // silhouettes while the shader samples the same depth for the fade.
                        target.BindColorReadOnlyDepth(cmd);
                        cmd.ResourceBarrierTransition(target.DepthResource,
                            Vortice.Direct3D12.ResourceStates.DepthWrite,
                            sampledDepthState);
                        captureDepthSampled = true;
                    }

                    // Hand water its protected ring budget now that terrain, references, and the below-water
                    // partition have finished allocating; the shadow reservation stays protected beneath it.
                    if (captureWaterRingReserved)
                    {
                        _ringBuffer12!.ReleaseTailReservation(WaterPassRingReservationBytes);
#pragma warning disable S1854 // release-once latch: kept accurate so a later-added consumer cannot double-release the ring reservation
                        captureWaterRingReserved = false;
#pragma warning restore S1854
                    }

                    if (captureWaterEnabled)
                    {
                        if (animationTimeSeconds is { } pinnedWaterClock)
                        {
                            _water!.RenderAtTime(
                                viewProj, cylinder, captureRenderOrigin, pinnedWaterClock);
                        }
                        else
                        {
                            // Live clock: the SAME overload the live frame calls, so the water's
                            // scroll/noise phase advances exactly as it does on screen.
                            _water!.Render(viewProj, cylinder, captureRenderOrigin);
                        }
                    }

                    _water?.SetWaterOpaqueSceneSnapshot(null, 0, 0);
                    if (captureWaterOpaqueSceneSnapshotPrepared)
                    {
                        target.RestoreWaterOpaqueSnapshot(cmd);
                        captureWaterOpaqueSceneSnapshotPrepared = false;
                    }

                    if (captureReferencesUseDepth)
                    {
                        if (!captureWaterUsesDepth)
                        {
                            target.BindColorOnly(cmd);
                            cmd.ResourceBarrierTransition(target.DepthResource,
                                Vortice.Direct3D12.ResourceStates.DepthWrite,
                                sampledDepthState);
                            captureDepthSampled = true;
                        }

                        target.BindColorReadOnlyDepth(cmd);
                    }

                    if (captureReferencesEnabled)
                    {
                        if (captureWaterTransparencyPartitioned)
                        {
                            _references!.RenderBlendedDeferredAtOrAboveWater(_water!, captureInputs.CameraPosition.Z);
                        }
                        else
                        {
                            _references!.RenderBlendedDeferred();
                        }
                    }

                    if (captureWaterUsesDepth || captureReferencesUseDepth)
                    {
                        target.BindColorOnly(cmd);
                        cmd.ResourceBarrierTransition(target.DepthResource,
                            sampledDepthState,
                            Vortice.Direct3D12.ResourceStates.DepthWrite);
                        captureDepthSampled = false;
                        target.Rebind(cmd); // restore depth for shadow replay / subsequent depth users
                    }
                }

                // Frame-end replay uses the capture's render origin. Only a coherent PRIME forces
                // the full ladder; real frames and the live loop retain ordinary scheduling.
                if (captureShadows)
                {
                    if (!isPrime && coherentShadowPrime && shadowPrimeContent != CaptureShadowContentKey())
                    {
                        throw new InvalidOperationException(
                            "Scene content changed between the completed shadow prime and real color. " +
                            "No image was saved from mismatched geometry and shadow maps.");
                    }

                    _ringBuffer12!.ReleaseTailReservation();
                    captureShadowRingReserved = false;
                    Log.Info(
                        "[Capture] shadow state pass={0}: mapHasContent={1} capturedBatches={2} boundParams=({3},{4:0.00000},{5:0.00000},{6})",
                        isPrime ? "prime" : "real", _shadowMap!.HasContent, _references!.ShadowDrawCount,
                        _lastBoundShadowParams.X, _lastBoundShadowParams.Y,
                        _lastBoundShadowParams.Z, _lastBoundShadowParams.W);
                    RecordSunShadowPass(cmd, captureRenderOrigin, captureInputs.CameraPosition,
                        forceCurrentLadder: forceCurrentShadowLadder,
                        captureArmedSunDirection: captureArmedSunDirection,
                        diagnosticDefer: isPrime && primeAttempts == 1 && deferFirstPrime,
                        clipmapDrawn: captureTerrainEnabled && captureClipmapDrawn);
                    // Submitted work is not sampled-map identity. The post-prime fingerprint and
                    // real-color binding events below identify the generation the saved image used.
                    Log.Info(
                        "[Capture] shadow result pass={0}: mode={1} cascadeMask=0x{2:X} capturedBatches={3} " +
                        "refDraws=[{4}] refInstances=[{5}] terrainCells=[{6}] " +
                        "animatedLeaves={7} animatedMeshes={8}",
                        isPrime ? "prime" : "real", _lastShadowMode, _lastShadowCascadeMask,
                        _lastShadowDrawCount,
                        string.Join(",", _lastShadowReferenceDrawsByCascade),
                        string.Join(",", _lastShadowReferenceInstancesByCascade),
                        string.Join(",", _lastShadowTerrainCellDrawsByCascade),
                        _references.ShadowDrawsIncludeAnimatedLeaves,
                        _references.ShadowDrawsIncludeAnimatedMeshes);
                    EmitCaptureShadowPassTelemetry(isPrime, primeAttempts, coherentShadowPrime,
                        isPrime && primeAttempts == 1 && deferFirstPrime);
                }

                if (!isPrime && InheritedStateTrace.IsEnabled)
                {
                    TraceInheritedState(InheritedStateTracePass.Capture, InheritedStateTracePhase.Exit);
                }

                if (!isPrime)
                {
                    target.RecordReadback(recorder);
                }

                // Return the pass to the target's documented ResolveDest/CopyDest + DepthWrite
                // baseline before closing the list — same steps as the failure path below.
                if (captureShadowRingReserved)
                {
                    _ringBuffer12!.ReleaseTailReservation();
                }

                _water?.SetWaterOpaqueSceneSnapshot(null, 0, 0);
                if (captureWaterOpaqueSceneSnapshotPrepared)
                {
                    target.RestoreWaterOpaqueSnapshot(cmd);
                }

                target.RestoreResolvedDepth(cmd);
                if (captureDepthSampled)
                {
                    target.BindColorOnly(cmd);
                    cmd.ResourceBarrierTransition(target.DepthResource,
                        sampledDepthState,
                        Vortice.Direct3D12.ResourceStates.DepthWrite);
                    target.Rebind(cmd);
                }

                recorder.EndFrame();
            }
            catch
            {
                try
                {
                    if (captureShadowRingReserved)
                    {
                        _ringBuffer12!.ReleaseTailReservation();
                    }

                    // Any exception after snapshot preparation or the depth transition still submits
                    // a self-consistent partial pass. The next PRIME/real pass can therefore begin
                    // from the target's documented ResolveDest/CopyDest + DepthWrite baseline.
                    // Stream mode: forget queued batches + free the deferred tail reservation
                    // (no-op when the legacy branch ran).
                    _water?.AbandonTransparencyStream();
                    _water?.SetWaterOpaqueSceneSnapshot(null, 0, 0);
                    if (captureWaterOpaqueSceneSnapshotPrepared)
                    {
                        target.RestoreWaterOpaqueSnapshot(cmd);
                    }

                    target.RestoreResolvedDepth(cmd);
                    if (captureDepthSampled)
                    {
                        target.BindColorOnly(cmd);
                        cmd.ResourceBarrierTransition(target.DepthResource,
                            sampledDepthState,
                            Vortice.Direct3D12.ResourceStates.DepthWrite);
                        target.Rebind(cmd);
                    }

                    recorder.EndFrame();
                }
                catch
                {
                    // Cleanup could not be recorded, so do not submit a list with uncertain state.
                    // Discarding the list means the GPU retains the previous pass's baseline states.
                    target.DiscardWaterOpaqueSnapshotPreparation();
                    target.DiscardResolvedDepthPreparation();
                    try
                    {
                        recorder.AbortFrame();
                    }
                    catch
                    {
                        /* Preserve the original capture exception. */
                    }
                }

                // Rethrow the ORIGINAL capture exception — a cleanup failure above must not mask it.
                throw;
            }

            if (!isPrime) break;

            var primeDecision = CaptureShadowPrimingPolicy.Decide(
                coherentShadowPrime, _lastShadowCompletedCascadeMask, primeAttempts);
            if (primeDecision == CaptureShadowPrimingDecision.Fail)
            {
                throw new InvalidOperationException(
                    $"Sun-shadow capture did not complete all cascades after {primeAttempts} primes " +
                    $"(completed=0x{_lastShadowCompletedCascadeMask:X}, defer={_lastShadowDeferredReason}). " +
                    "No image was saved from stale shadow maps.");
            }

            if (primeDecision == CaptureShadowPrimingDecision.Ready)
            {
                // This helper stays synchronous: yielding here could let a live frame overwrite
                // the accepted maps before the real color pass samples them.
                var fingerprints = fingerprintShadows ? ReadCaptureShadowFingerprints() : null;
                EmitCaptureShadowSampleTelemetry("post-prime", primeAttempts, captureRenderOrigin,
                    _shadowMap!.GetSampleConstants(captureRenderOrigin), fingerprints);
                shadowPrimeContent = CaptureShadowContentKey();
                shadowPrimeReady = true;
            }
        }

        var captureReferenceStats = captureReferencesEnabled ? _references!.LastStats : null;
        var captureWaterStats = captureWaterEnabled ? _water!.LastStats : null;
        // A capture that draws the ground grids reports their stats, never the near terrain's (review K25-5).
        var captureGroundStats = captureClipmapDrawn ? _terrainClipmap!.LastStats : _terrain?.LastStats;
        var captureTerrainStats = captureTerrainEnabled ? captureGroundStats : null;

        // This compact event is deliberately emitted as soon as the offscreen command lists have
        // been submitted.  The much larger capture-state payload below describes visual parity,
        // but an A/B also needs proof that this capture itself traversed the requested reference
        // submission path and carried real geometry; scored live-frame averages cannot prove that.
        EmitCaptureRenderPathTelemetry(captureReferenceStats, captureWaterStats, captureTerrainStats);

        var skyPreviewLabel = StarfieldEnvironmentRenderingApproximation.SkyPreviewLabel(
            _data?.Game ?? Core.Games.BethesdaGame.Unknown,
            captureInputs.ShowSky && captureInputs.World.Sky.RendersExteriorSky);
        Profiler_LastCaptureScenarioSnapshot = BuildProfilerScenarioSnapshot(
            captureInputs.World,
            weatherTransition,
            skyBand,
            atmo,
            masserDirection,
            masserDrawAlpha,
            animationTimeSeconds ?? 0f,
            captureReferenceStats,
            captureWaterStats,
            tonemap,
            weatherImageSpaceEvaluation,
            target.TonemapHistoryReset,
            target.TonemapHistoryResetReason,
            target.SampleCount) with { SkyPreviewLabel = skyPreviewLabel };

        EmitCaptureParityTelemetry(
            captureInputs.World,
            skyPreviewLabel, activeWeather, skyBand, cloudSourceIndices, atmo, tonemap,
            masserDirection, masserFade, masserDrawAlpha,
            secundaDirection, secundaFade, secundaDrawAlpha,
            captureReferenceStats,
            captureWaterStats,
            captureTerrainStats,
            target, w, h, animationTimeSeconds);

        fenceValue = recorder.LastSubmittedFenceValue;
        _gpu12!.PumpDebugMessages();

        // The real pass recorded one more shadow pass on the ordinary schedule. With the animation clock pinned and
        // a moving caster present it is an animated refresh: each near cascade copies its static cache and redraws
        // only the moving casters. Its maps must therefore hash equal to the post-prime ones.
        if (captureShadows && fingerprintShadows)
        {
            EmitCaptureShadowSampleTelemetry("post-real", primeAttempts, captureRenderOrigin,
                _shadowMap!.GetSampleConstants(captureRenderOrigin), ReadCaptureShadowFingerprints());
        }

        // Shadow-map diagnostics: env FALLOUT_VIEWER_SHADOW_DUMP=1 → read each cascade back after
        // the capture and log its occupancy (nonzero texels, depth range, bounding box).
        // Distinguishes "replay wrote nothing" from "sampling misses the content" without a GPU
        // debugger.
        if (captureShadows && Environment.GetEnvironmentVariable("FALLOUT_VIEWER_SHADOW_DUMP") == "1" &&
            _shadowMap is { HasContent: true } dumpMap)
        {
            for (var cascade = 0;
                 cascade < Core.Formats.Nif.Rendering.D3D12.ShadowMapRenderer12.CascadeCount;
                 cascade++)
            {
                recorder.BeginFrame();
                Vortice.Direct3D12.ID3D12Resource? dumpBuffer = null;
                uint dumpPitch = 0;
                try
                {
                    dumpBuffer = dumpMap.RecordDiagnosticReadback(recorder.CommandList, cascade, out dumpPitch);
                }
                finally
                {
                    recorder.EndFrame();
                }

                WaitForFrameFence(_gpu12.FrameFence, recorder.LastSubmittedFenceValue);
                WorldViewCaptureTelemetry.AnalyzeAndLogShadowDump(dumpBuffer!, dumpMap.Resolution, dumpPitch, cascade);
            }
        }

        var frameFence = _gpu12.FrameFence;
        return await Task.Run(() =>
        {
            WaitForFrameFence(frameFence, fenceValue);
            var bgra = target.ReadbackToBytes(); // BGRA (B8G8R8A8_UNorm)
            // A perspective screenshot is an OPAQUE display image. The tonemap resolve passes the HDR
            // scene color's alpha straight through (tonemap.frag.hlsl returns float4(rgb, hdr.a)), and
            // grass alpha-to-coverage leaves FRACTIONAL coverage in that alpha channel — so without this
            // the readback PNG gets transparent holes around grass (invisible in the opaque-swapchain
            // live view, but real in the file). The RGB is already the resolved/composited scene, so
            // force the alpha fully opaque. The tiled export keeps its own transparent-background alpha
            // for map compositing — that is a separate readback path (Export3D.cs), unaffected.
            for (var i = 3; i < bgra.Length; i += 4) bgra[i] = 255;
            return bgra;
        });
    }

    private RendererProfilerScenarioSnapshot BuildProfilerScenarioSnapshot(
        FrameWorldContext world,
        ResolvedWeatherTransition weatherTransition,
        AtmosphereState.WeatherBandBlend atmosphericColorBand,
        AtmosphereState.Resolved atmosphere,
        Vector3 masserDirection,
        float masserDrawAlpha,
        float animationTimeSeconds,
        WorldRenderStats? referenceStats,
        WorldRenderStats? waterStats,
        GpuTonemapSettings tonemap,
        WeatherImageSpaceEvaluation? weatherImageSpaceEvaluation,
        bool tonemapHistoryReset,
        string? tonemapHistoryResetReason,
        int sceneSampleCount)
    {
        var game = _data?.Game ?? Core.Games.BethesdaGame.Unknown;
        var moonProfile = MoonProfile;
        var phaseLengthDays = _currentClimateTiming.MoonPhaseDays > 0
            ? _currentClimateTiming.MoonPhaseDays
            : moonProfile.PhaseLengthDays;
        var primaryPhase = moonProfile.HasMoon
            ? moonProfile.PhaseIndex(_gameDay, phaseLengthDays)
            : -1;

        var currentSources = WorldViewCaptureTelemetry.CaptureCloudSourceIndices(weatherTransition.CurrentWeather);
        var outgoingSources = WorldViewCaptureTelemetry.CaptureCloudSourceIndices(weatherTransition.OutgoingWeather);
        var cloudLayers = currentSources
            .Concat(outgoingSources)
            .Distinct()
            .Order()
            .Select(sourceIndex =>
            {
                var transition = WeatherCloudTransitionResolver.Resolve(
                    weatherTransition.CurrentWeather,
                    weatherTransition.OutgoingWeather,
                    sourceIndex,
                    weatherTransition.CurrentWeatherWeight,
                    game);
                return new RendererProfilerCloudLayerSnapshot(
                    sourceIndex,
                    transition.ScrollVelocity,
                    WeatherCloudTransitionResolver.OffsetAtTime(
                        transition.ScrollVelocity, animationTimeSeconds));
            })
            .ToArray();
        var weatherImageSpaceContributions = weatherImageSpaceEvaluation?.Contributions
            .Select(contribution => new RendererProfilerWeatherImageSpaceContributionSnapshot(
                contribution.Band.ToString(),
                contribution.ModifierFormId,
                ResolveWeatherImageSpaceModifierEditorId(
                    contribution.ModifierFormId, tonemap.ModernFamily is not null),
                contribution.Weight,
                contribution.TimelineTime))
            .ToArray() ?? [];

        return new RendererProfilerScenarioSnapshot(
            game,
            SelectedWorldspaceEditorId(world.WorldspaceSelectionIndex),
            weatherTransition.CurrentWeather?.EditorId,
            _gameHour,
            _gameDay,
            animationTimeSeconds,
            atmosphere.SunWorldDirection,
            atmosphere.SunBillboardDirection,
            moonProfile.MoonCount,
            masserDirection,
            masserDrawAlpha,
            primaryPhase,
            phaseLengthDays,
            cloudLayers,
            waterStats?.WaterDraws ?? 0,
            waterStats?.WaterPipeline,
            waterStats?.WaterNoisePrepassUsed ?? false,
            waterStats?.WaterMapResolved.ToArray() ?? [],
            _waterAppearanceSelection.WaterFormId,
            _waterAppearanceSelection.Water?.EditorId,
            _waterAppearanceSelection.SourceTelemetry,
            _waterAppearanceSelection.CellFormId,
            tonemap.HistoryKey,
            tonemapHistoryReset,
            tonemapHistoryResetReason,
            new RendererProfilerClimateTimingSnapshot(
                _currentClimateTiming.SunriseBeginHour,
                _currentClimateTiming.SunriseEndHour,
                _currentClimateTiming.SunsetBeginHour,
                _currentClimateTiming.SunsetEndHour),
            new RendererProfilerAtmosphericColorBandSnapshot(
                atmosphericColorBand.From.ToString(),
                atmosphericColorBand.To.ToString(),
                atmosphericColorBand.ToWeight),
            weatherImageSpaceContributions,
            new RendererProfilerTonemapSnapshot(
                tonemap.TargetLum,
                tonemap.TintR,
                tonemap.TintG,
                tonemap.TintB,
                tonemap.TintAmount),
            waterStats?.WaterTechnique,
            waterStats?.WaterTelemetryUnavailableReason,
            SceneSampleCount: sceneSampleCount,
            FnvSls1009Draws: referenceStats?.ReferenceFnvSls1009Draws ?? 0,
            FnvSls1009Instances: referenceStats?.ReferenceFnvSls1009Instances ?? 0,
            FnvSls1013Draws: referenceStats?.ReferenceFnvSls1013Draws ?? 0,
            FnvSls1013Instances: referenceStats?.ReferenceFnvSls1013Instances ?? 0,
            PlacedLightCount: referenceStats?.ReferencePlacedLightCount ?? 0,
            FnvClassicBasicLightingEnabled:
            referenceStats?.ReferenceFnvClassicBasicLightingEnabled ?? false,
            FnvClassicBasicFallbackDraws:
            referenceStats?.ReferenceFnvClassicBasicFallbackDraws ?? 0,
            FnvClassicBasicFallbackInstances:
            referenceStats?.ReferenceFnvClassicBasicFallbackInstances ?? 0,
            FnvClassicBasicFallbackReason:
            referenceStats?.ReferenceFnvClassicBasicFallbackReason,
            FnvActiveAdtBaseDraws:
            referenceStats?.ReferenceFnvActiveAdtBaseDraws ?? 0,
            FnvActiveAdtBaseInstances:
            referenceStats?.ReferenceFnvActiveAdtBaseInstances ?? 0,
            FnvActiveAdtBaseVertexColorDraws:
            referenceStats?.ReferenceFnvActiveAdtBaseVertexColorDraws ?? 0,
            FnvActiveAdtBaseVertexColorInstances:
            referenceStats?.ReferenceFnvActiveAdtBaseVertexColorInstances ?? 0,
            FnvActiveAdtBaseEnabled:
            referenceStats?.ReferenceFnvActiveAdtBaseEnabled ?? false,
            FnvActiveAdtBaseFallbackDraws:
            referenceStats?.ReferenceFnvActiveAdtBaseFallbackDraws ?? 0,
            FnvActiveAdtBaseFallbackInstances:
            referenceStats?.ReferenceFnvActiveAdtBaseFallbackInstances ?? 0,
            FnvActiveAdtBaseFallbackReason:
            referenceStats?.ReferenceFnvActiveAdtBaseFallbackReason);
    }

    private string? ResolveWeatherImageSpaceModifierEditorId(uint modifierFormId, bool modern)
    {
        if (modern)
        {
            return _data?.ImageSpacesByFormId.TryGetValue(modifierFormId, out var imageSpace) == true
                ? imageSpace.EditorId
                : null;
        }

        return _data?.ImageSpaceModifiersByFormId.TryGetValue(modifierFormId, out var modifier) == true
            ? modifier.EditorId
            : null;
    }

    private AtmosphereState.WeatherBandBlend CaptureWeatherBand(WeatherRecord? weather)
    {
        WeatherColor? referenceColor = null;
        var skyUpperIndex = (int)WeatherColorType.SkyUpper;
        if (weather is not null && skyUpperIndex < weather.Colors.Count)
        {
            referenceColor = weather.Colors[skyUpperIndex];
        }

        var hasAuthoredHighNoon = referenceColor?.Bands.HighNoon.HasValue == true;
        return AtmosphereState.SelectWeatherBandBlend(
            _gameHour,
            _currentClimateTiming,
            _data?.Game ?? Core.Games.BethesdaGame.Unknown,
            referenceColor?.Bands.HasModernTransitions == true,
            hasAuthoredHighNoon);
    }

    private static void EmitCaptureRenderPathTelemetry(
        WorldRenderStats? referenceStats,
        WorldRenderStats? waterStats,
        WorldRenderStats? terrainStats)
    {
        RendererProfilerTrace.Event("capture-render-path", new Dictionary<string, object?>
        {
            ["referenceStatsAvailable"] = referenceStats is not null,
            ["terrainStatsAvailable"] = terrainStats is not null,
            ["waterStatsAvailable"] = waterStats is not null,
            ["referenceDrawn"] = referenceStats?.ReferenceDrawn ?? 0,
            ["referenceSubmeshDraws"] = referenceStats?.ReferenceSubmeshDraws ?? 0,
            ["referenceInstances"] = referenceStats?.ReferenceInstances ?? 0,
            ["referenceOpaqueSurvivingDraws"] = referenceStats?.ReferenceOpaqueSurvivingDraws ?? 0,
            ["terrainDraws"] = terrainStats?.TerrainDraws ?? 0,
            ["waterDraws"] = waterStats?.WaterDraws ?? 0,
            ["referenceOpaqueIndirectActive"] = referenceStats?.ReferenceOpaqueIndirectActive ?? false,
            ["referenceOpaqueDirectDraws"] = referenceStats?.ReferenceOpaqueDirectDraws ?? 0,
            ["referenceOpaqueIndirectDraws"] = referenceStats?.ReferenceOpaqueIndirectDraws ?? 0,
            ["referenceBlendedIndirectDraws"] = referenceStats?.ReferenceBlendedIndirectDraws ?? 0,
            ["referenceBlendedIndirectExecuteCalls"] = referenceStats?.ReferenceBlendedIndirectExecuteCalls ?? 0,
            ["referenceOpaqueIndirectExecuteCalls"] =
                referenceStats?.ReferenceOpaqueIndirectExecuteCalls ?? 0,
            ["referenceOpaqueIndirectArgumentBytes"] =
                referenceStats?.ReferenceOpaqueIndirectArgumentBytes ?? 0,
            ["referenceOpaqueIndirectFallbackReason"] =
                referenceStats?.ReferenceOpaqueIndirectFallbackReason ?? 0,
            ["referenceModernStandardShaderActive"] =
                referenceStats?.ReferenceModernStandardShaderActive ?? false,
            ["referenceModernStandardBatches"] = referenceStats?.ReferenceModernStandardBatches ?? 0,
            ["referenceModernStandardInstances"] = referenceStats?.ReferenceModernStandardInstances ?? 0,
            ["referenceStaticOpaquePacketActive"] =
                referenceStats?.ReferenceStaticOpaquePacketActive ?? false,
            ["referenceStaticOpaquePacketHit"] = referenceStats?.ReferenceStaticOpaquePacketHit ?? false,
            ["referenceStaticOpaquePacketBatches"] =
                referenceStats?.ReferenceStaticOpaquePacketBatches ?? 0,
            ["referenceStaticOpaquePacketInstances"] =
                referenceStats?.ReferenceStaticOpaquePacketInstances ?? 0,
            ["referenceStaticOpaquePacketRuns"] = referenceStats?.ReferenceStaticOpaquePacketRuns ?? 0,
            ["referenceStaticOpaquePacketBytes"] = referenceStats?.ReferenceStaticOpaquePacketBytes ?? 0,
            ["referenceStaticOpaquePacketSavedMatrixBytes"] =
                referenceStats?.ReferenceStaticOpaquePacketSavedMatrixBytes ?? 0,
            ["referenceStaticOpaquePacketSavedConstantBytes"] =
                referenceStats?.ReferenceStaticOpaquePacketSavedConstantBytes ?? 0,
            ["referenceStaticOpaquePacketSavedArgumentBytes"] =
                referenceStats?.ReferenceStaticOpaquePacketSavedArgumentBytes ?? 0,
            ["referenceStaticOpaquePacketFallbackReason"] =
                referenceStats?.ReferenceStaticOpaquePacketFallbackReason ?? 0
        });
    }

    private void EmitCaptureParityTelemetry(
        FrameWorldContext world,
        string? skyPreviewLabel,
        WeatherRecord? weather,
        AtmosphereState.WeatherBandBlend band,
        int[] cloudSourceIndices,
        AtmosphereState.Resolved atmo,
        GpuTonemapSettings tonemap,
        Vector3 masserDirection,
        float masserPathFade,
        float masserDrawAlpha,
        Vector3 secundaDirection,
        float secundaPathFade,
        float secundaDrawAlpha,
        WorldRenderStats? referenceStats,
        WorldRenderStats? waterStats,
        WorldRenderStats? terrainStats,
        GpuOffscreenSceneTarget12 target,
        int pixelWidth,
        int pixelHeight,
        float? animationTimeSeconds)
    {
        static float[] Vec3(Vector3 value) => [value.X, value.Y, value.Z];
        static float[] Vec4(Vector4 value) => [value.X, value.Y, value.Z, value.W];

        static Dictionary<string, object?>? WthsColor(StarfieldBlendableColorPatch? color)
        {
            if (color is null)
            {
                return null;
            }

            return new Dictionary<string, object?>
            {
                ["operation"] = color.Operation,
                ["value"] = color.Value is { } value
                    ? new float?[] { value.X, value.Y, value.Z, value.W }
                    : null,
                ["blendAmount"] = color.BlendAmount
            };
        }

        var game = _data?.Game ?? Core.Games.BethesdaGame.Unknown;
        var interior = _selectedInterior;
        var skyContext = world.Sky;
        var behavesLikeExterior = skyContext.BehavesLikeExterior;
        var showsSky = skyContext.ShowsSky;
        var usesSkyLighting = skyContext.UsesSkyLighting;
        var worldspace = skyContext.Worldspace;
        var climate = ResolveClimate(skyContext);
        var weatherSettingsResolution = ResolveClimateDefaultWeatherSettings(skyContext);
        var starfieldEnvironmentRoute = CurrentStarfieldEnvironmentRoute(skyContext);
        var starfieldCelestialRoute = CurrentStarfieldCelestialRoute(skyContext);
        var starfieldRenderSunPreset = StarfieldSunPresetForRenderingApproximation(
            starfieldEnvironmentRoute,
            starfieldCelestialRoute);
        var weatherTransition = ResolveSelectedWeatherTransition(world);
        var splineWeatherWind = Fo4BendableSplineWind.ResolveWeather(
            weatherTransition.CurrentWeather?.Data,
            weatherTransition.OutgoingWeather?.Data,
            weatherTransition.CurrentWeatherWeight,
            interior is not null,
            WindDirection);
        var waterSelection = _waterAppearanceSelection;
        var waterRecord = waterSelection.Water;

        var (cloudU, cloudV) = WorldViewCaptureTelemetry.CaptureCloudSpeeds(weather, cloudSourceIndices);
        var outgoingCloudSourceIndices =
            WorldViewCaptureTelemetry.CaptureCloudSourceIndices(weatherTransition.OutgoingWeather);
        var (outgoingCloudU, outgoingCloudV) =
            WorldViewCaptureTelemetry.CaptureCloudSpeeds(weatherTransition.OutgoingWeather, outgoingCloudSourceIndices);
        var outgoingCloudBand = CaptureWeatherBand(weatherTransition.OutgoingWeather);
        var transitionCloudSourceIndices = cloudSourceIndices
            .Concat(outgoingCloudSourceIndices)
            .Distinct()
            .Order()
            .ToArray();
        var transitionCloudU = new float[transitionCloudSourceIndices.Length];
        var transitionCloudV = new float[transitionCloudSourceIndices.Length];
        var transitionCloudOffsetU = new float[transitionCloudSourceIndices.Length];
        var transitionCloudOffsetV = new float[transitionCloudSourceIndices.Length];
        var transitionCloudTextureModes = new string[transitionCloudSourceIndices.Length];
        for (var i = 0; i < transitionCloudSourceIndices.Length; i++)
        {
            var transition = WeatherCloudTransitionResolver.Resolve(
                weather,
                weatherTransition.OutgoingWeather,
                transitionCloudSourceIndices[i],
                weatherTransition.CurrentWeatherWeight,
                game);
            transitionCloudU[i] = transition.ScrollVelocity.X;
            transitionCloudV[i] = transition.ScrollVelocity.Y;
            var pinnedOffset = WeatherCloudTransitionResolver.OffsetAtTime(
                transition.ScrollVelocity, animationTimeSeconds ?? 0f);
            transitionCloudOffsetU[i] = pinnedOffset.X;
            transitionCloudOffsetV[i] = pinnedOffset.Y;
            if (weatherTransition.OutgoingWeather is null)
            {
                transitionCloudTextureModes[i] = "atomic";
            }
            else
            {
                transitionCloudTextureModes[i] = game == BethesdaGame.Morrowind
                    ? "two-morrowind-cloud-caps"
                    : transition.CoalescesTexturePasses
                    ? "same-texture-coalesced"
                    : "different-texture-weighted-draw-fallback";
            }
        }

        var cookedCloudSourceIndices = _skyGeometry?.GetCookedCloudSourceIndices() ?? [];
        var cookedCloudDrawCandidateCounts = cookedCloudSourceIndices
            .Select(sourceIndex => _skyGeometry?.GetCookedCloudDrawCandidateCount(sourceIndex) ?? 0)
            .ToArray();
        var activeCloudDrawCandidateCounts = cookedCloudSourceIndices
            .Select(sourceIndex => _skyGeometry?.GetCookedCloudDrawCandidateCount(
                sourceIndex, activeOnly: true) ?? 0)
            .ToArray();
        var cookedCloudTopologyModes = cookedCloudSourceIndices
            .Select((sourceIndex, index) =>
            {
                if (weatherTransition.OutgoingWeather is null)
                {
                    return "atomic-single-texture";
                }

                if (cookedCloudDrawCandidateCounts[index] > 1)
                {
                    return game == BethesdaGame.Morrowind
                        ? "two-morrowind-cloud-caps"
                        : "different-texture-weighted-draw-fallback";
                }

                var transition = WeatherCloudTransitionResolver.Resolve(
                    weather,
                    weatherTransition.OutgoingWeather,
                    sourceIndex,
                    weatherTransition.CurrentWeatherWeight,
                    game);
                return transition.CoalescesTexturePasses
                    ? "same-texture-coalesced"
                    : "single-texture-fade";
            })
            .ToArray();

        var fields = RendererProfilerTrace.CameraPoseFields(Profiler_CameraPose);
        fields["game"] = game.ToString();
        if (skyPreviewLabel is not null) fields["skyPreviewLabel"] = skyPreviewLabel;
        fields["capturePixelWidth"] = pixelWidth;
        fields["capturePixelHeight"] = pixelHeight;
        fields["captureMsaa"] = target.IsMsaa;
        fields["animationClockPinned"] = animationTimeSeconds is not null;
        fields["animationClockSeconds"] = animationTimeSeconds;
        fields["sourceFilePath"] = _data?.SourceFilePath;
        fields["sourceFileName"] = _data?.SourceFilePath is { Length: > 0 } sourcePath
            ? Path.GetFileName(sourcePath)
            : null;
        fields["loadOrderPaths"] = _data?.AdditionalDataPaths?.ToArray() ?? [];
        var assetReceipts = (_meshArchives?.Selection.Receipts() ?? [])
                .Concat(_referenceTextureResolver?.AssetSelection?.Receipts() ?? [])
                .Concat(_referenceGpuTextureResolver12?.AssetSelection?.Receipts() ?? [])
                .Concat(_textureResolver12?.AssetReadReceipts ?? []).Distinct().ToArray();
        fields["assetReadReceiptsJson"] = AssetSelectionJson.Serialize(assetReceipts);
        fields["assetReceiptScope"] = "scene-session-recent-reads";
        fields["assetReceiptsTruncated"] = _meshArchives?.Selection.ReceiptsTruncated == true ||
            _referenceTextureResolver?.AssetSelection?.ReceiptsTruncated == true ||
            _referenceGpuTextureResolver12?.AssetSelection?.ReceiptsTruncated == true ||
            _textureResolver12?.AssetReceiptsTruncated == true;
        var assetRecords = _data?.AssetRecords ?? WorldAssetRecordCatalog.Unavailable("Unavailable");
        fields["assetRecordView"] = assetRecords.Mode;
        fields["assetDeclaredModelUsesJson"] = AssetSelectionJson.SerializeUses(assetRecords.DeclaredModelUses(assetReceipts).Bind(assetReceipts));
        fields["assetDeclaredModelUseScope"] = "selected-base-fields-sharing-recent-requests; placement-and-draw-unestablished";
        var selectedPath = _selectedReference?.ModelPath;
        if (string.IsNullOrEmpty(selectedPath) && _selectedReference is { } selectedPlacement)
            selectedPath = _data?.ModelPathIndex.GetValueOrDefault(selectedPlacement.BaseFormId);
        fields["assetSelectedPlacementUsesJson"] = AssetSelectionJson.SerializeUses(_selectedReference is { } placement
            ? assetRecords.PlacementUses(placement, selectedPath).Bind(assetReceipts) : AssetUseGraph.Empty);
        fields["assetSelectedPlacementUseScope"] = "selected-placement-declarations; recent-request-bindings";
        fields["assetComponentOwnerStatus"] = "static-model-fields; actor-components-in-world-actor-mesh-events";
        fields["assetParsedSourceHashStatus"] = "Unavailable";
        fields["assetEnginePriorityVerified"] = false;
        fields["loadOrderFileNames"] = _data?.AdditionalDataPaths?
            .Select(static path => Path.GetFileName(path)).ToArray() ?? [];
        fields["masterList"] = null;
        fields["masterListUnavailableReason"] =
            "parsed TES4 master names are not retained in WorldViewData; source and active load-order paths are reported instead";
        string sceneKind;
        if (interior is null)
        {
            sceneKind = worldspace is null ? "unlinked-exterior" : "exterior";
        }
        else if (behavesLikeExterior)
        {
            sceneKind = "interior-behaves-like-exterior";
        }
        else
        {
            sceneKind = showsSky ? "interior-shows-sky" : "interior";
        }

        fields["sceneKind"] = sceneKind;
        fields["worldspaceFormId"] = worldspace?.FormId;
        fields["worldspaceFormIdHex"] = worldspace is null ? null : $"0x{worldspace.FormId:X8}";
        fields["worldspaceEditorId"] = worldspace?.EditorId;
        string? worldspaceIdentityUnavailableReason = null;
        if (worldspace is null)
        {
            if (interior is null)
            {
                worldspaceIdentityUnavailableReason =
                    "the selected exterior cell set is not linked to a retained WRLD record";
            }
            else if (skyContext.RendersExteriorSky)
            {
                worldspaceIdentityUnavailableReason =
                    "the selected sky-bearing interior has no retained parent WRLD record";
            }
            else
            {
                worldspaceIdentityUnavailableReason =
                    "ordinary interiors do not resolve a sky-bearing parent WRLD";
            }
        }

        fields["worldspaceIdentityUnavailableReason"] = worldspaceIdentityUnavailableReason;
        fields["interiorFormId"] = interior?.FormId;
        fields["interiorFormIdHex"] = interior is null ? null : $"0x{interior.FormId:X8}";
        fields["interiorEditorId"] = interior?.EditorId;
        fields["interiorIdentityUnavailableReason"] = interior is null
            ? "the active scene is not an interior"
            : null;
        fields["interiorBehavesLikeExterior"] = behavesLikeExterior;
        fields["interiorShowsSky"] = showsSky;
        fields["interiorUsesSkyLighting"] = usesSkyLighting;
        fields["cellClimateOverrideFormId"] = skyContext.CellClimateFormId;
        fields["cellClimateOverrideFormIdHex"] = skyContext.CellClimateFormId is { } cellClimateId
            ? $"0x{cellClimateId:X8}"
            : null;
        string skyClimateSelectionSource;
        if (climate is not null && skyContext.CellClimateFormId == climate.FormId)
        {
            skyClimateSelectionSource = "cell-xccm";
        }
        else if (climate is not null && skyContext.WorldspaceClimateFormId == climate.FormId)
        {
            skyClimateSelectionSource = "worldspace-cnam";
        }
        else if (climate is not null)
        {
            skyClimateSelectionSource = "game-default";
        }
        else
        {
            skyClimateSelectionSource = skyContext.RendersExteriorSky
                ? "unresolved"
                : "ordinary-interior-none";
        }

        fields["skyClimateSelectionSource"] = skyClimateSelectionSource;
        fields["climateFormId"] = climate?.FormId;
        fields["climateFormIdHex"] = climate is null ? null : $"0x{climate.FormId:X8}";
        fields["climateEditorId"] = climate?.EditorId;
        fields["climateIdentityUnavailableReason"] = climate is null
            ? "no retained climate resolves for the active scene"
            : null;
        fields["gameHour"] = _gameHour;
        fields["gameDay"] = _gameDay;
        fields["weather"] = weather?.EditorId;
        fields["weatherFormId"] = weather?.FormId;
        fields["weatherFormIdHex"] = weather is null ? null : $"0x{weather.FormId:X8}";
        fields["weatherEditorId"] = weather?.EditorId;
        fields["weatherSelectionSource"] = weatherTransition.Telemetry;
        fields["outgoingWeatherFormId"] = weatherTransition.OutgoingWeather?.FormId;
        fields["outgoingWeatherFormIdHex"] = weatherTransition.OutgoingWeather is { } outgoingWeather
            ? $"0x{outgoingWeather.FormId:X8}"
            : null;
        fields["outgoingWeatherEditorId"] = weatherTransition.OutgoingWeather?.EditorId;
        fields["currentWeatherWeight"] = weatherTransition.CurrentWeatherWeight;
        fields["authoredCurrentWeatherFormId"] = weatherTransition.AuthoredCurrentWeatherFormId;
        fields["authoredCurrentWeatherFormIdHex"] = weatherTransition.AuthoredCurrentWeatherFormId is
            { } authoredCurrentId
            ? $"0x{authoredCurrentId:X8}"
            : null;
        fields["authoredOutgoingWeatherFormId"] = weatherTransition.AuthoredOutgoingWeatherFormId;
        fields["authoredOutgoingWeatherFormIdHex"] = weatherTransition.AuthoredOutgoingWeatherFormId is
            { } authoredOutgoingId
            ? $"0x{authoredOutgoingId:X8}"
            : null;
        fields["authoredCurrentWeatherWeight"] = weatherTransition.AuthoredCurrentWeatherWeight;
        fields["weatherModifierElapsedSeconds"] = weatherTransition.ModifierElapsedSeconds;
        fields["weatherModifierElapsedUnavailableReason"] =
            weatherTransition.UsesRuntimeTransition && weatherTransition.ModifierElapsedSeconds is null
                ? "the recovered FNV Sky layout does not expose the separate animatable-IMAD elapsed clock"
                : null;
        fields["weatherIdentityUnavailableReason"] = weather is null
            ? "no selected or climate-default WTHR record resolved"
            : null;
        fields["sunriseBegin"] = _currentClimateTiming.SunriseBeginHour;
        fields["sunriseEnd"] = _currentClimateTiming.SunriseEndHour;
        fields["sunsetBegin"] = _currentClimateTiming.SunsetBeginHour;
        fields["sunsetEnd"] = _currentClimateTiming.SunsetEndHour;
        fields["bandFrom"] = band.From.ToString();
        fields["bandTo"] = band.To.ToString();
        fields["bandToWeight"] = band.ToWeight;
        string colorBandSchedule;
        var firstWeatherColor = weather is { Colors.Count: > 0 } ? weather.Colors[0] : null;
        if (firstWeatherColor?.Bands.HasModernTransitions == true)
        {
            colorBandSchedule = "modern-eight-band";
        }
        else
        {
            // Label by what the SCHEDULER actually keys on — the SkyUpper column's authored
            // HighNoon band (see ResolveWeatherBandBlend above) — not by game. FO3 records
            // carrying HighNoon were mislabeled "classic-four-band" while actually being
            // scheduled on the high-noon identity.
            var skyUpperIndex = (int)WeatherColorType.SkyUpper;
            var schedulerColor = weather is not null && skyUpperIndex < weather.Colors.Count
                ? weather.Colors[skyUpperIndex]
                : null;
            colorBandSchedule = schedulerColor?.Bands.HighNoon.HasValue == true
                ? "fnv-high-noon"
                : "classic-four-band";
        }

        fields["colorBand"] = new Dictionary<string, object?>
        {
            ["from"] = band.From.ToString(),
            ["to"] = band.To.ToString(),
            ["fromWeight"] = 1f - band.ToWeight,
            ["toWeight"] = band.ToWeight,
            ["schedule"] = colorBandSchedule
        };
        fields["weatherColorBands"] = WorldViewCaptureTelemetry.CaptureWeatherColorBands(weather, band);
        fields["weatherColorBandsUnavailableReason"] = weather?.Colors.Count > 0
            ? null
            : "the active WTHR has no retained NAM0 color rows";
        fields["directionalAmbientCubeBand"] = WorldViewCaptureTelemetry.CaptureAmbientCubeBand(weather, band);
        fields["directionalAmbientCubeUnavailableReason"] =
            weather?.DirectionalAmbientCubes is null
                ? "the active WTHR has no retained DALC direction cubes"
                : null;
        fields["cloudSourceIndices"] = cloudSourceIndices;
        fields["cloudSourceIndicesScope"] =
            "authored nonblank WTHR texture slots; may include alpha placeholders, unresolved textures, or slots with no cooked NIF shape";
        fields["outgoingCloudSourceIndices"] = outgoingCloudSourceIndices;
        fields["cloudCurrentWeatherWeight"] = weatherTransition.CurrentWeatherWeight;
        fields["cloudOutgoingWeatherWeight"] = weatherTransition.OutgoingWeather is null
            ? 0f
            : 1f - weatherTransition.CurrentWeatherWeight;
        fields["cloudSpeedU"] = cloudU;
        fields["cloudSpeedV"] = cloudV;
        fields["cloudLayers"] = WorldViewCaptureTelemetry.CaptureCloudLayers(weather, cloudSourceIndices, band);
        string? cloudLayersUnavailableReason = null;
        if (cloudSourceIndices.Length == 0)
        {
            cloudLayersUnavailableReason = weather is null
                ? "no active WTHR record resolved"
                : "the active WTHR has no textured cloud layers";
        }

        fields["cloudLayersUnavailableReason"] = cloudLayersUnavailableReason;
        fields["outgoingCloudSpeedU"] = outgoingCloudU;
        fields["outgoingCloudSpeedV"] = outgoingCloudV;
        fields["outgoingCloudLayers"] = WorldViewCaptureTelemetry.CaptureCloudLayers(
            weatherTransition.OutgoingWeather,
            outgoingCloudSourceIndices,
            outgoingCloudBand);
        string? outgoingCloudLayersUnavailableReason = null;
        if (outgoingCloudSourceIndices.Length == 0)
        {
            outgoingCloudLayersUnavailableReason = weatherTransition.OutgoingWeather is null
                ? "the applied weather transition has no outgoing WTHR"
                : "the outgoing WTHR has no textured cloud layers";
        }

        fields["outgoingCloudLayersUnavailableReason"] = outgoingCloudLayersUnavailableReason;
        fields["cloudTransitionSourceIndices"] = transitionCloudSourceIndices;
        fields["cloudSharedScrollVelocityU"] = transitionCloudU;
        fields["cloudSharedScrollVelocityV"] = transitionCloudV;
        fields["cloudSharedScrollOffsetU"] = transitionCloudOffsetU;
        fields["cloudSharedScrollOffsetV"] = transitionCloudOffsetV;
        fields["cloudTransitionTextureModes"] = transitionCloudTextureModes;
        fields["cloudTransitionDiagnosticsScope"] =
            "authored transition calculation; use cloudCooked* fields as evidence of resolved renderer topology";
        fields["cloudCookedSourceIndices"] = cookedCloudSourceIndices;
        fields["cloudCookedDrawCandidateCounts"] = cookedCloudDrawCandidateCounts;
        fields["cloudActiveDrawCandidateCounts"] = activeCloudDrawCandidateCounts;
        fields["cloudCookedTopologyModes"] = cookedCloudTopologyModes;
        string? cloudCookedTopologyUnavailableReason;
        if (_skyGeometry is null)
        {
            cloudCookedTopologyUnavailableReason = "the sky-geometry renderer is unavailable";
        }
        else if (cookedCloudSourceIndices.Length == 0)
        {
            cloudCookedTopologyUnavailableReason = "no cloud layer resolved both NIF geometry and texture";
        }
        else
        {
            cloudCookedTopologyUnavailableReason = null;
        }

        fields["cloudCookedTopologyUnavailableReason"] = cloudCookedTopologyUnavailableReason;
        string cloudScrollTopology;
        if (cookedCloudSourceIndices.Length == 0)
        {
            cloudScrollTopology = "no cooked cloud draw candidates; authored transition diagnostics only";
        }
        else if (weatherTransition.OutgoingWeather is null)
        {
            cloudScrollTopology = "atomic one-offset cooked topology";
        }
        else if (cookedCloudDrawCandidateCounts.Any(static count => count > 1))
        {
            cloudScrollTopology = "one shared offset; unlike textures retain the SKY-15 weighted-draw fallback";
        }
        else
        {
            cloudScrollTopology = "one shared offset; cooked topology uses one texture candidate per source";
        }

        fields["cloudScrollTopology"] = cloudScrollTopology;

        var sunProfile = SkySunProfile.ForGame(game);
        var isMorrowindSun = game == Core.Games.BethesdaGame.Morrowind;
        var sunXExtreme = isMorrowindSun ? null : GmstFloat("fSunXExtreme");
        var sunYExtreme = isMorrowindSun ? null : GmstFloat("fSunYExtreme");
        var sunAlphaTransition = isMorrowindSun ? null : GmstFloat("fSunAlphaTransTime");
        var defaultSunSource = isMorrowindSun ? "Morrowind.exe fixed ray" : "game profile fallback";
        var sunProjection = sunProfile.ResolveBillboardProjection(
            SkyBillboardRenderer12.ClassicRadius * _unitScale,
            _gameHour,
            _currentClimateTiming,
            sunXExtreme,
            sunYExtreme,
            alphaTransitionHours: sunAlphaTransition);

        // Preserve the historical key as the light direction, but report the raw billboard direction
        // independently: FO4 floors only the former at fSunShadowMinAngle.
        fields["sunDirection"] = Vec3(atmo.SunWorldDirection);
        fields["sunLightDirection"] = Vec3(atmo.SunWorldDirection);
        fields["sunBillboardDirection"] = Vec3(atmo.SunBillboardDirection);
        fields["sunLightingColor"] = Vec3(atmo.SunColor);
        fields["resolvedAmbientMeanColor"] = Vec3(atmo.AmbientColor);
        fields["resolvedFogNearColor"] = Vec3(atmo.FogColor);
        fields["resolvedFogFarColor"] = Vec3(atmo.FogFarColor);
        fields["resolvedFogNearDistance"] = atmo.FogNear;
        fields["resolvedFogFarDistance"] = atmo.FogFar;
        fields["resolvedFogPower"] = atmo.FogPower;
        fields["resolvedFogMaxOpacity"] = atmo.FogMaxOpacity;
        // Preserve sunColor for capture-schema compatibility, but make its disc-only semantics
        // explicit so it is not mistaken for the directional-light color above.
        fields["sunColor"] = Vec4(atmo.SunDiscColor);
        fields["sunDiscColor"] = Vec4(atmo.SunDiscColor);
        fields["sunColorSemantics"] = "legacy alias of sunDiscColor (authored WTHR Sun RGBX)";
        fields["sunGlareColor"] = Vec4(atmo.SunGlareColor);
        fields["sunGlareIntensity"] = atmo.SunGlareIntensity;
        fields["sunDrawAlpha"] = atmo.SunDiscDrawAlpha;
        fields["sunGlareDrawAlpha"] = atmo.SunGlareDrawAlpha;
        fields["starsColor"] = Vec4(atmo.StarsColor);
        fields["starVisibility"] = atmo.StarVisibility;
        fields["starsDrawAlpha"] = atmo.StarsDrawAlpha;
        fields["starVisibilitySource"] = game is Core.Games.BethesdaGame.Skyrim or
            Core.Games.BethesdaGame.Fallout4
            ? "recovered Stars::Update color-window midpoints"
            : "legacy daylight-derived fallback";
        fields["moonGlareColor"] = Vec4(atmo.MoonGlareColor);
        fields["celestialFourthByteSemantics"] = "retained RGBX padding; ignored for draw visibility";
        fields["sunProjection"] = new Dictionary<string, object?>
        {
            ["recoveredTriangleProjection"] = sunProfile.HasRecoveredTriangleProjection,
            ["rawPathLength"] = sunProjection.RawPathLength,
            ["projectionDirection"] = Vec3(sunProjection.Direction),
            ["discHalfSize"] = sunProjection.HalfSizes.Disc,
            ["glareHalfSize"] = sunProjection.HalfSizes.Glare,
            ["authoredDiscHalfExtent"] = sunProfile.DefaultDiscHalfExtent,
            ["authoredGlareHalfExtent"] = sunProfile.DefaultGlareHalfExtent,
            ["sizeSource"] = isMorrowindSun ? "Morrowind.exe fixed quad vertices" : sunProfile.HasRecoveredTriangleProjection
                ? "shipped INI profile default; runtime INI settings are not retained"
                : "legacy calibrated viewer fraction",
            ["sunXExtreme"] = sunXExtreme ?? sunProfile.DefaultSunXExtreme,
            ["sunXExtremeSource"] = sunXExtreme is not null ? "GMST" : defaultSunSource,
            ["sunYExtreme"] = sunYExtreme ?? sunProfile.DefaultSunYExtreme,
            ["sunYExtremeSource"] = sunYExtreme is not null ? "GMST" : defaultSunSource,
            ["alphaTransitionHours"] = sunAlphaTransition ?? sunProfile.DefaultAlphaTransitionHours,
            ["alphaTransitionSource"] = isMorrowindSun ? "unpadded TES3 weather clock"
                : sunAlphaTransition is not null ? "GMST" : "game profile fallback"
        };
        fields["masserDirection"] = Vec3(masserDirection);
        fields["masserPathFade"] = masserPathFade;
        fields["masserDrawAlpha"] = masserDrawAlpha;
        fields["secundaDirection"] = Vec3(secundaDirection);
        fields["secundaPathFade"] = secundaPathFade;
        fields["secundaDrawAlpha"] = secundaDrawAlpha;
        var climateWeatherSettings = climate?.WeatherSettingsTypes ?? [];
        string climateWeatherArchitecture;
        if (game != Core.Games.BethesdaGame.Starfield)
        {
            climateWeatherArchitecture = "legacy-wthr";
        }
        else if (climateWeatherSettings.Count > 0)
        {
            climateWeatherArchitecture = "starfield-wths-reflection";
        }
        else
        {
            climateWeatherArchitecture = climate?.WeatherTypes.Count > 0 ? "legacy-wthr" : "none";
        }

        fields["climateWeatherArchitecture"] = climateWeatherArchitecture;
        fields["climateLegacyWeatherCount"] = climate?.WeatherTypes.Count ?? 0;
        fields["climateWeatherSettingsCount"] = climateWeatherSettings.Count;
        fields["climateWeatherSettings"] = climateWeatherSettings.Select(entry =>
            new Dictionary<string, object?>
            {
                ["formId"] = $"0x{entry.WeatherSettingsFormId:X8}",
                ["chance"] = entry.Chance,
                ["globalFormId"] = entry.GlobalFormId == 0 ? null : $"0x{entry.GlobalFormId:X8}"
            }).ToArray();
        var effectiveWeatherSettings = weatherSettingsResolution?.EffectivePatch;
        const StarfieldEnvironmentApproximationChannels weatherProjectionMask =
            StarfieldEnvironmentApproximationChannels.WeatherFogNear |
            StarfieldEnvironmentApproximationChannels.WeatherFogFar |
            StarfieldEnvironmentApproximationChannels.WeatherSunDisc |
            StarfieldEnvironmentApproximationChannels.WeatherSunGlare;
        const StarfieldEnvironmentApproximationChannels sunPresetProjectionMask =
            StarfieldEnvironmentApproximationChannels.SunPresetDiscColor |
            StarfieldEnvironmentApproximationChannels.SunPresetGlareColor;
        var appliedWeatherChannels = _starfieldEnvironmentAppliedChannels & weatherProjectionMask;
        var appliedSunPresetChannels = _starfieldEnvironmentAppliedChannels & sunPresetProjectionMask;
        var rejectedWeatherChannels = _starfieldEnvironmentRejectedChannels & weatherProjectionMask;
        var rejectedSunPresetChannels = _starfieldEnvironmentRejectedChannels & sunPresetProjectionMask;
        var volumetricLightingTelemetry = weatherSettingsResolution?.IsResolved == true
            ? StarfieldEnvironmentCaptureTelemetry.ProjectVolumetricLighting(
                effectiveWeatherSettings?.VolumetricLightingFormId,
                _data?.VolumetricLightingByFormId)
            : null;
        var cloudFormTelemetry = weatherSettingsResolution?.IsResolved == true
            ? StarfieldEnvironmentCaptureTelemetry.ProjectCloudForm(
                effectiveWeatherSettings?.CloudsFormId,
                _data?.CloudFormsByFormId)
            : null;
        // The live viewer now supplies the exact ATMO target selected by the unique PNDT inverse
        // route. This remains a static source-backed route, not a claim about CE2 weather randomisation.
        var atmosphereFormId = starfieldEnvironmentRoute?.PlanetCandidate?.Planet.Body.Atmosphere.AtmosphereFormId;
        var atmosphereTelemetry = game == Core.Games.BethesdaGame.Starfield
            ? StarfieldEnvironmentCaptureTelemetry.ProjectAtmosphere(
                atmosphereFormId,
                _data?.AtmospheresByFormId)
            : null;
        fields["starfieldAtmosphereSourceData"] = atmosphereTelemetry;
        if (game != Core.Games.BethesdaGame.Starfield)
        {
            fields["starfieldEnvironmentRoute"] = null;
        }
        else
        {
            fields["starfieldEnvironmentRoute"] = new Dictionary<string, object?>
            {
                ["worldspaceFormId"] = worldspace is null ? null : $"0x{worldspace.FormId:X8}",
                ["status"] = starfieldEnvironmentRoute?.Status.ToString() ?? "not-selected",
                ["failureDetail"] = starfieldEnvironmentRoute?.FailureDetail,
                ["planetFormId"] = starfieldEnvironmentRoute?.PlanetCandidate is { } planetCandidate
                    ? $"0x{planetCandidate.Planet.FormId:X8}"
                    : null,
                ["atmosphereFormId"] = atmosphereFormId is { } selectedAtmosphereFormId
                    ? $"0x{selectedAtmosphereFormId:X8}"
                    : null,
                ["atmosphereSunPresetOverrideFormId"] = starfieldEnvironmentRoute?.SunPresetOverrideFormId is
                    { } atmosphereSunOverrideFormId
                    ? $"0x{atmosphereSunOverrideFormId:X8}"
                    : null,
                ["climateFormId"] = starfieldEnvironmentRoute?.Climate is { } routeClimate
                    ? $"0x{routeClimate.FormId:X8}"
                    : null,
                ["weatherSettingsFormId"] = starfieldEnvironmentRoute?.WeatherSettingsChoice is { } routeWeather
                    ? $"0x{routeWeather.WeatherSettingsFormId:X8}"
                    : null,
                ["selectionScope"] =
                    "unique WRLD←PNDT→ATMO→CLMT→WTHS static route; CE2 weighted/runtime transitions are not inferred"
            };
        }

        // The projected sun preset has one source of record; everything else is a distinct
        // fail-closed reason, so this is a ladder rather than a value expression.
        string sunPresetRenderSource;
        if (starfieldRenderSunPreset is not null)
        {
            sunPresetRenderSource = "primary STDT PNAM→SUNP";
        }
        else if (starfieldEnvironmentRoute?.SunPresetOverrideFormId is
                     { } nonzeroAtmosphereOverride && nonzeroAtmosphereOverride != 0)
        {
            sunPresetRenderSource = "blocked: nonzero ATMO override precedence/combination is unresolved";
        }
        else if (starfieldEnvironmentRoute is { } environmentRoute &&
                 environmentRoute.Status != StarfieldEnvironmentRouteStatus.MissingAtmosphereReference &&
                 environmentRoute.Atmosphere?.IsResolved != true)
        {
            sunPresetRenderSource = "blocked: ATMO override state did not resolve";
        }
        else
        {
            sunPresetRenderSource = "unavailable";
        }

        if (game != Core.Games.BethesdaGame.Starfield)
        {
            fields["starfieldCelestialRoute"] = null;
        }
        else
        {
            fields["starfieldCelestialRoute"] = new Dictionary<string, object?>
            {
                ["status"] = starfieldCelestialRoute?.Status.ToString() ?? "not-selected",
                ["failureDetail"] = starfieldCelestialRoute?.FailureDetail,
                ["systemId"] = starfieldCelestialRoute?.PlanetCandidate.Planet.Body.SystemId,
                ["primaryStarDataFormId"] = starfieldCelestialRoute?.PrimaryStar is { } primaryStar
                    ? $"0x{primaryStar.Star.FormId:X8}"
                    : null,
                ["primarySunPresetFormId"] = starfieldCelestialRoute?.PrimaryStar?.AuthoredSunPresetFormId is
                    { } primarySunPresetFormId
                    ? $"0x{primarySunPresetFormId:X8}"
                    : null,
                ["primarySunDiskTexture"] =
                    starfieldCelestialRoute?.PrimaryStar?.EffectiveSunPreset?.SunDiskTexture,
                ["primarySunIlluminance"] =
                    starfieldCelestialRoute?.PrimaryStar?.EffectiveSunPreset?.SunIlluminance,
                ["projectedSunDiskTexture"] = starfieldRenderSunPreset?.SunDiskTexture,
                ["binaryStarDataFormId"] = starfieldCelestialRoute?.BinaryStar is { } binaryStar
                    ? $"0x{binaryStar.Star.FormId:X8}"
                    : null,
                ["sunPresetRenderSource"] = sunPresetRenderSource,
                ["projectedStarScope"] =
                    "primary SUNP disc/glare colors and disc texture only; draw visibility/placement/illuminance/TODD unresolved"
            };
        }

        fields["starfieldEnvironmentRendering"] = game != Core.Games.BethesdaGame.Starfield
            ? null
            : new Dictionary<string, object?>
            {
                ["projection"] = StarfieldEnvironmentApproximationResult.Name,
                ["appliedChannels"] = _starfieldEnvironmentAppliedChannels.ToString(),
                ["weatherAppliedChannels"] = appliedWeatherChannels.ToString(),
                ["sunPresetAppliedChannels"] = appliedSunPresetChannels.ToString(),
                ["rejectedChannels"] = _starfieldEnvironmentRejectedChannels.ToString(),
                ["weatherRejectedChannels"] = rejectedWeatherChannels.ToString(),
                ["sunPresetRejectedChannels"] = rejectedSunPresetChannels.ToString(),
                ["drawVisibilityProven"] = false,
                ["ce2ParityClaimed"] = false
            };
        if (weatherSettingsResolution is null)
        {
            fields["selectedClimateWeatherSettings"] = null;
        }
        else
        {
            string renderingStatus;
            if (!weatherSettingsResolution.IsResolved)
            {
                renderingStatus = $"WTHS resolution failed closed: {weatherSettingsResolution.Status}";
            }
            else if (appliedWeatherChannels != StarfieldEnvironmentApproximationChannels.None)
            {
                renderingStatus =
                    "listed WTHS Set channels were projected into viewer atmosphere state; draw visibility is not implied";
            }
            else if (rejectedWeatherChannels != StarfieldEnvironmentApproximationChannels.None)
            {
                renderingStatus =
                    "resolved WTHS supported channels were rejected as incomplete, nonfinite, or not a Set operation";
            }
            else
            {
                renderingStatus =
                    "resolved WTHS supplied no supported complete Set channel to the viewer atmosphere projection";
            }

            fields["selectedClimateWeatherSettings"] = new Dictionary<string, object?>
            {
                ["selectionScope"] =
                    "active unique PNDT→ATMO→CLMT WSLT choice; weighted/global/runtime transitions fail closed",
                ["targetFormId"] = $"0x{weatherSettingsResolution.TargetFormId:X8}",
                ["status"] = weatherSettingsResolution.Status.ToString(),
                ["inheritanceChain"] = weatherSettingsResolution.InheritanceChain
                    .Select(formId => $"0x{formId:X8}").ToArray(),
                ["failureFormId"] = weatherSettingsResolution.FailureFormId is { } failureFormId
                    ? $"0x{failureFormId:X8}"
                    : null,
                ["failureDetail"] = weatherSettingsResolution.FailureDetail,
                ["weatherChoiceWeight"] = effectiveWeatherSettings?.WeatherChoice?.Weight,
                ["imageSpaceFormId"] = effectiveWeatherSettings?.ImageSpaceFormId is { } imageSpaceFormId
                    ? $"0x{imageSpaceFormId:X8}"
                    : null,
                ["imageSpaceNightFormId"] = effectiveWeatherSettings?.ImageSpaceNightFormId is { } nightImageSpaceFormId
                    ? $"0x{nightImageSpaceFormId:X8}"
                    : null,
                ["volumetricLightingFormId"] = effectiveWeatherSettings?.VolumetricLightingFormId is
                    { } volumetricFormId
                    ? $"0x{volumetricFormId:X8}"
                    : null,
                ["cloudsFormId"] = effectiveWeatherSettings?.CloudsFormId is { } cloudsFormId
                    ? $"0x{cloudsFormId:X8}"
                    : null,
                ["volumetricLighting"] = volumetricLightingTelemetry,
                ["cloudForm"] = cloudFormTelemetry,
                ["lensFlareFormId"] = effectiveWeatherSettings?.LensFlareFormId is { } lensFlareFormId
                    ? $"0x{lensFlareFormId:X8}"
                    : null,
                ["colors"] = effectiveWeatherSettings?.Colors is { } colors
                    ? new Dictionary<string, object?>
                    {
                        ["effectLighting"] = WthsColor(colors.EffectLighting),
                        ["fogFar"] = WthsColor(colors.FogFar),
                        ["fogFarHigh"] = WthsColor(colors.FogFarHigh),
                        ["fogNear"] = WthsColor(colors.FogNear),
                        ["fogNearHigh"] = WthsColor(colors.FogNearHigh),
                        ["sun"] = WthsColor(colors.Sun),
                        ["sunGlare"] = WthsColor(colors.SunGlare),
                        ["sunlight"] = WthsColor(colors.Sunlight),
                        ["moonGlare"] = WthsColor(colors.MoonGlare),
                        ["moonlight"] = WthsColor(colors.Moonlight)
                    }
                    : null,
                ["renderingStatus"] = renderingStatus
            };
        }

        string climateWeatherSettingsDecodeStatus;
        if (game != Core.Games.BethesdaGame.Starfield)
        {
            climateWeatherSettingsDecodeStatus = "not-applicable";
        }
        else if (climate is null)
        {
            climateWeatherSettingsDecodeStatus =
                "no resolved CLMT for the active Starfield environment route: " +
                $"{starfieldEnvironmentRoute?.Status.ToString() ?? "not-selected"}";
        }
        else if (climateWeatherSettings.Count == 0)
        {
            climateWeatherSettingsDecodeStatus = "no WSLT entries on the resolved CLMT";
        }
        else if (weatherSettingsResolution?.IsResolved != true)
        {
            climateWeatherSettingsDecodeStatus =
                $"WTHS resolution failed closed: {weatherSettingsResolution?.Status.ToString() ?? "unavailable"}";
        }
        else
        {
            climateWeatherSettingsDecodeStatus =
                appliedWeatherChannels != StarfieldEnvironmentApproximationChannels.None
                    ? "WTHS REFL/RDIF resolved; bounded source-backed channels projected into viewer state"
                    : "WTHS REFL/RDIF resolved; no supported bounded channel was projected";
        }

        fields["climateWeatherSettingsDecodeStatus"] = climateWeatherSettingsDecodeStatus;

        string? authoredSkyGeometryUnavailableReason;
        if (game != Core.Games.BethesdaGame.Starfield)
        {
            authoredSkyGeometryUnavailableReason = null;
        }
        else if (climate is null)
        {
            authoredSkyGeometryUnavailableReason =
                "No CLMT resolved for the active Starfield environment route " +
                $"({starfieldEnvironmentRoute?.Status.ToString() ?? "not-selected"}); " +
                "CLDF/ATMO scattering and TODD geometry are not implemented";
        }
        else
        {
            authoredSkyGeometryUnavailableReason = string.IsNullOrWhiteSpace(climate.ModelPath)
                ? "Resolved Starfield CLMT has no sky MODL; CLDF/ATMO scattering and TODD geometry are not implemented"
                : null;
        }

        fields["authoredSkyGeometryUnavailableReason"] = authoredSkyGeometryUnavailableReason;
        fields["authoredAtmosphere"] = new Dictionary<string, object?>
        {
            ["rawOverride"] = EnvironmentVariables.Get(AuthoredSkyArchitecture.EnvironmentVariableName),
            ["explicitOverride"] = AuthoredSkyArchitecture.ExplicitOverride,
            ["policyEnabled"] = _authoredAtmospherePolicyEnabled,
            ["nifPath"] = _authoredAtmosphereNifPath,
            ["recoveredSkyLayerCount"] = _authoredAtmosphereRecoveredSkyLayerCount,
            ["recovered"] = _authoredAtmosphereRecoveredSkyLayerCount > 0
        };
        var moonProfile = MoonProfile;
        var phaseLengthDays = _currentClimateTiming.MoonPhaseDays > 0
            ? _currentClimateTiming.MoonPhaseDays
            : moonProfile.PhaseLengthDays;
        var masserPhase = moonProfile.HasMoon
            ? moonProfile.PhaseIndex(_gameDay, phaseLengthDays)
            : -1;
        var secundaPhase = moonProfile.HasSecondMoon
            ? moonProfile.PhaseIndex(_gameDay, phaseLengthDays, secondary: true)
            : -1;
        var primaryGmstFraction = moonProfile.PrimaryUsesSecundaSize
            ? _data?.MoonSecondaryHalfSizeFraction
            : _data?.MoonPrimaryHalfSizeFraction;
        var primaryMoonFraction = primaryGmstFraction ?? moonProfile.PrimaryHalfSizeFraction;
        var secondaryMoonFraction = _data?.MoonSecondaryHalfSizeFraction ??
                                    moonProfile.SecondaryHalfSizeFraction;
        const uint noSkyTexture = SkyBillboardRenderer12.NoTexture;
        fields["celestialProfile"] = new Dictionary<string, object?>
        {
            ["pathFamily"] = moonProfile.PathFamily.ToString(),
            ["moonCount"] = moonProfile.MoonCount,
            ["phaseLengthDays"] = phaseLengthDays,
            ["masserPhase"] = masserPhase,
            ["secundaPhase"] = secundaPhase,
            ["masserSpeed"] = GmstFloat("fMasserSpeed"),
            ["secundaSpeed"] = GmstFloat("fSecundaSpeed"),
            ["masserZOffset"] = GmstFloat("fMasserZOffset"),
            ["secundaZOffset"] = GmstFloat("fSecundaZOffset"),
            ["primaryHalfSizeFraction"] = primaryMoonFraction,
            ["secondaryHalfSizeFraction"] = secondaryMoonFraction,
            ["primarySizeSource"] = primaryGmstFraction is not null ? "gmst" : "game-profile-fallback",
            ["secondarySizeSource"] = _data?.MoonSecondaryHalfSizeFraction is not null
                ? "gmst"
                : "game-profile-fallback"
        };
        fields["celestialTextures"] = new Dictionary<string, object?>
        {
            ["skyGeometryNif"] = climate?.ModelPath,
            ["sun"] = _resolvedSkyTexturePaths?.Sun,
            ["sunResolved"] = _sunDiscTexIndex != noSkyTexture,
            ["sunGlare"] = _resolvedSkyTexturePaths?.SunGlare,
            ["sunGlareResolved"] = _sunGlareTexIndex != noSkyTexture,
            ["stars"] = _resolvedSkyTexturePaths?.Star,
            ["moon"] = _resolvedSkyTexturePaths?.Moon,
            ["moonResolved"] = _moonTexIndex != noSkyTexture,
            ["secunda"] = _resolvedSkyTexturePaths?.Secunda,
            ["secundaResolved"] = _moonSecundaTexIndex != noSkyTexture
        };
        string? celestialUnavailableReason;
        if (interior is not null && !behavesLikeExterior)
        {
            celestialUnavailableReason = "billboard celestial bodies are not rendered in an ordinary interior";
        }
        else if (_resolvedSkyTexturePaths is null)
        {
            celestialUnavailableReason = "sky texture resolution did not produce a retained path set";
        }
        else
        {
            celestialUnavailableReason = null;
        }

        fields["celestialUnavailableReason"] = celestialUnavailableReason;

        fields["tonemapMode"] = tonemap.Mode.ToString();
        fields["tonemapExposure"] = tonemap.Exposure;
        fields["tonemapTargetLum"] = tonemap.TargetLum;
        fields["tonemapUpperLumClamp"] = tonemap.UpperLumClamp;
        fields["tonemapAdaptFactor"] = tonemap.AdaptFactor;
        fields["tonemapAdaptFactorFast"] = tonemap.AdaptFactorFast;
        fields["tonemapEyeAdaptSpeed"] = tonemap.EyeAdaptSpeed;
        fields["tonemapEmissiveMult"] = tonemap.EmissiveMult;
        fields["tonemapSunlightScale"] = tonemap.SunlightScale;
        fields["sceneSunlightScale"] = GpuTonemapSettings.ResolveSceneSunlightScale(
            tonemap,
            game,
            HdrGuiActive && Environment.GetEnvironmentVariable("FALLOUT_VIEWER_HDR") != "0",
            isInterior: interior is not null);
        fields["tonemapGrassScale"] = tonemap.GrassScale;
        fields["sceneGrassScale"] = GpuTonemapSettings.ResolveSceneGrassScale(
            tonemap,
            game,
            HdrGuiActive && Environment.GetEnvironmentVariable("FALLOUT_VIEWER_HDR") != "0",
            isInterior: interior is not null);
        fields["tonemapSkyScale"] = tonemap.SkyScale;
        var sceneSkyTransform = GpuTonemapSettings.ResolveSceneSkyColorTransform(
            tonemap,
            game,
            HdrGuiActive && Environment.GetEnvironmentVariable("FALLOUT_VIEWER_HDR") != "0",
            isInterior: interior is not null);
        fields["sceneSkyScale"] = sceneSkyTransform.Scale;
        fields["sceneSkyBias"] = sceneSkyTransform.Bias;
        // Reported as an exact classification of the transform the renderer was handed, not a
        // tolerance test: any nonzero bias is an add, and any scale that is not exactly 1 is a
        // multiply, because that is precisely what the shader will do with these values.
        string sceneSkyOperation;
        if (sceneSkyTransform.Bias is not 0f)
        {
            sceneSkyOperation = "add";
        }
        else
        {
            sceneSkyOperation = sceneSkyTransform.Scale is not 1f ? "multiply" : "identity";
        }

        fields["sceneSkyOperation"] = sceneSkyOperation;
        fields["tonemapSaturation"] = tonemap.Saturation;
        fields["tonemapContrastAvgLum"] = tonemap.ContrastAvgLum;
        fields["tonemapContrast"] = tonemap.Contrast;
        fields["tonemapBrightness"] = tonemap.Brightness;
        if (tonemap.Mode == GpuTonemapMode.EngineSkyrim)
            fields["skyrimDisplayProfile"] = tonemap.UsesSkyrimSeStockDisplay
                ? "PC Special Edition stock Reinhard RGB, neutral output gamma"
                : "Original Skyrim RGB";
        fields["tonemapCinematicFlags"] = tonemap.CinematicFlags.ToString();
        fields["tonemapTint"] = new[] { tonemap.TintR, tonemap.TintG, tonemap.TintB, tonemap.TintAmount };
        fields["tonemapBloomEnabled"] = tonemap.BloomEnabled;
        fields["tonemapBlurRadius"] = tonemap.BlurRadius;
        fields["tonemapBlurPasses"] = tonemap.BlurPasses;
        var bloomExecution = GpuTonemapExecutionPlan.Create(
            enabled: true,
            tonemap.Mode,
            tonemap.BloomEnabled,
            tonemap.BrightScale);
        var tes4BloomTopology = bloomExecution.EngineMode
                                && tonemap.Mode == GpuTonemapMode.EngineFo3Fnv
                                && tonemap.ClassicBloomTopology ==
                                ClassicHdrBloomTopology.Tes4SeparateBrightPassCumulative;
        var bloomPlan = tes4BloomTopology
            ? ClassicHdrPassPlan.CreateTes4(
                pixelWidth, pixelHeight, bloomExecution.BloomActive, tonemap.BlurPasses)
            : ClassicHdrPassPlan.Create(
                pixelWidth, pixelHeight, bloomExecution.BloomActive, tonemap.BlurPasses);
        fields["tonemapClassicBloomTopology"] = bloomPlan.BloomTopology.ToString();
        fields["tonemapEffectiveBlurPairs"] = bloomPlan.BloomEnabled ? bloomPlan.BlurPairCount : 0;
        fields["tonemapBrightPassDraws"] = bloomPlan.BrightPassDrawCount;
        fields["tonemapBrightPassBlurDraws"] = bloomPlan.BrightPassBlurDrawCount;
        fields["tonemapBlurAxisDraws"] = bloomPlan.BlurDrawCount;
        fields["tonemapBrightScale"] = tonemap.BrightScale;
        fields["tonemapBrightClamp"] = tonemap.BrightClamp;
        fields["tonemapModernFamily"] = tonemap.ModernFamily?.ToString();
        string weatherImageSpaceApplication;
        if (_weatherImageSpaceEvaluation is null)
        {
            weatherImageSpaceApplication = "inactive";
        }
        else if (tonemap.ModernFamily is null)
        {
            weatherImageSpaceApplication = "classic";
        }
        else if (tonemap.Mode == GpuTonemapMode.CreationModern)
        {
            weatherImageSpaceApplication = "creation-modern-full";
        }
        else if (tonemap.Mode == GpuTonemapMode.EngineSkyrim)
        {
            weatherImageSpaceApplication = tonemap.UsesSkyrimSeStockDisplay
                ? "skyrim-se-stock-reinhard-rgb-oldrim-upstream"
                : "skyrim-retail-display-exact-reduction-no-bloom";
        }
        else if (tonemap.Mode == GpuTonemapMode.EngineFallout4)
        {
            weatherImageSpaceApplication = "fallout4-retail-adaptation-tonemap-no-bloom-no-lut";
        }
        else
        {
            weatherImageSpaceApplication = "scene-physical-only";
        }

        fields["weatherImageSpaceApplication"] = weatherImageSpaceApplication;
        // FO4-NIGHT: the adapted luminance lives on the GPU (the 1x1 history), so the receipt records the stage's
        // inputs, not the exposure.
        fields["tonemapFallout4Inputs"] = tonemap.Mode == GpuTonemapMode.EngineFallout4
            ? new Dictionary<string, object?>
            {
                ["autoExposureMin"] = tonemap.AutoExposureMin,
                ["autoExposureMax"] = tonemap.AutoExposureMax,
                ["middleGray"] = tonemap.MiddleGray,
                ["tonemapE"] = tonemap.TonemapE,
                ["eyeAdaptSpeed"] = tonemap.EyeAdaptSpeed,
                ["adaptFactor"] = tonemap.AdaptFactor
            }
            : null;
        fields["directionalAmbientUploaded"] =
            AuthoredSkyArchitecture.SelectDirectionalAmbientForUpload(
                game, AuthoredSkyArchitecture.ExplicitOverride, atmo.DirectionalAmbient) is not null;
        fields["tonemapHistoryKey"] = $"0x{tonemap.HistoryKey:X16}";
        fields["tonemapHistoryReset"] = target.TonemapHistoryReset;
        fields["tonemapHistoryResetReason"] = target.TonemapHistoryResetReason;
        fields["baseImageSpace"] = new Dictionary<string, object?>
        {
            ["source"] = _tonemapBaseImageSpaceSource,
            ["worldspaceRouteStatus"] = _tonemapBaseImageSpaceSelection.WorldspaceRouteStatus,
            ["worldspaceRoutePath"] = _tonemapBaseImageSpaceSelection.WorldspaceRoutePath,
            ["formId"] = _tonemapBaseImageSpaceFormId,
            ["formIdHex"] = _tonemapBaseImageSpaceFormId is { } baseImageSpaceId
                ? $"0x{baseImageSpaceId:X8}"
                : null,
            ["editorId"] = _tonemapBaseImageSpaceEditorId,
            ["contextWorldspaceFormId"] = _tonemapBaseImageSpaceSelection.ContextWorldspaceFormId,
            ["contextWorldspaceFormIdHex"] = _tonemapBaseImageSpaceSelection.ContextWorldspaceFormId is
                { } contextWorldId
                ? $"0x{contextWorldId:X8}"
                : null,
            ["sourceWorldspaceFormId"] = _tonemapBaseImageSpaceSelection.SourceWorldspaceFormId,
            ["sourceWorldspaceFormIdHex"] = _tonemapBaseImageSpaceSelection.SourceWorldspaceFormId is { } sourceWorldId
                ? $"0x{sourceWorldId:X8}"
                : null,
            ["cellContextSource"] = _tonemapBaseImageSpaceSelection.CellContext.SourceTelemetry,
            ["cellFormId"] = _tonemapBaseImageSpaceSelection.CellContext.CellFormId,
            ["cellFormIdHex"] = _tonemapBaseImageSpaceSelection.CellContext.CellFormId is { } cellId
                ? $"0x{cellId:X8}"
                : null,
            ["cellEditorId"] = _tonemapBaseImageSpaceSelection.CellContext.Cell?.EditorId,
            ["cellGridX"] = _tonemapBaseImageSpaceSelection.CellContext.GridX,
            ["cellGridY"] = _tonemapBaseImageSpaceSelection.CellContext.GridY,
            ["unavailableReason"] = _tonemapBaseImageSpaceUnavailableReason
        };
        fields["weatherImageSpace"] = _weatherImageSpaceTelemetry;
        fields["weatherImageSpaceContributions"] = _weatherImageSpaceEvaluation?.Contributions
            .Select(contribution =>
            {
                string? editorId = null;
                string recordType;
                var recordResolved = false;
                if (tonemap.ModernFamily is not null)
                {
                    recordType = "IMGS";
                    if (_data?.ImageSpacesByFormId.TryGetValue(
                            contribution.ModifierFormId, out var imgs) == true)
                    {
                        editorId = imgs.EditorId;
                        recordResolved = true;
                    }
                }
                else
                {
                    recordType = "IMAD";
                    if (_data?.ImageSpaceModifiersByFormId.TryGetValue(
                            contribution.ModifierFormId, out var imad) == true)
                    {
                        editorId = imad.EditorId;
                        recordResolved = true;
                    }
                }

                return new Dictionary<string, object?>
                {
                    ["weatherFormId"] = contribution.WeatherFormId,
                    ["weatherFormIdHex"] = $"0x{contribution.WeatherFormId:X8}",
                    ["band"] = contribution.Band.ToString(),
                    ["recordType"] = recordType,
                    ["recordFormId"] = contribution.ModifierFormId,
                    ["recordFormIdHex"] = $"0x{contribution.ModifierFormId:X8}",
                    ["recordEditorId"] = editorId,
                    ["weight"] = contribution.Weight,
                    ["timelineTime"] = contribution.TimelineTime,
                    ["recordResolved"] = recordResolved
                };
            }).ToArray() ?? [];
        fields["weatherImageSpaceChannels"] = _weatherImageSpaceEvaluation?.Channels
            .ToDictionary(
                static pair => pair.Key.ToString(),
                static pair => (object?)new Dictionary<string, object?>
                {
                    ["multiply"] = pair.Value.Multiply,
                    ["add"] = pair.Value.Add
                },
                StringComparer.Ordinal) ?? new Dictionary<string, object?>();
        string? weatherImageSpaceUnavailableReason;
        if (_weatherImageSpaceEvaluation is not null)
        {
            weatherImageSpaceUnavailableReason = null;
        }
        else if (Environment.GetEnvironmentVariable("FALLOUT_VIEWER_HDR") == "0")
        {
            weatherImageSpaceUnavailableReason =
                "tonemap infrastructure is disabled; weather image-space bands were not applied";
        }
        else if (!HdrGuiActive
                 && GpuTonemapSettings.ParseTonemapModeOverride(
                     Environment.GetEnvironmentVariable("FALLOUT_VIEWER_TONEMAP")) is null
                 && game is not (Core.Games.BethesdaGame.Fallout3 or
                     Core.Games.BethesdaGame.FalloutNewVegas))
        {
            weatherImageSpaceUnavailableReason =
                "this game family does not apply weather image-space bands with GUI HDR off";
        }
        else if (_imagespaceMode == ImagespaceSelectionMode.None)
        {
            weatherImageSpaceUnavailableReason = "image-space modifiers are disabled";
        }
        else if (_imagespaceMode == ImagespaceSelectionMode.Explicit)
        {
            weatherImageSpaceUnavailableReason =
                "an explicit imagespace selection is active; weather image-space bands are suppressed";
        }
        else if (interior is not null && !behavesLikeExterior)
        {
            weatherImageSpaceUnavailableReason = "weather image-space bands are not applied to an ordinary interior";
        }
        else if (weather?.ImageSpaceModifiers is null
                 && weatherTransition.OutgoingWeather?.ImageSpaceModifiers is null)
        {
            weatherImageSpaceUnavailableReason = "the active WTHR has no retained time-band IMAD/IMGS references";
        }
        else
        {
            weatherImageSpaceUnavailableReason =
                "the active game family does not route WTHR bands through the implemented evaluator";
        }

        fields["weatherImageSpaceUnavailableReason"] = weatherImageSpaceUnavailableReason;

        fields["fnvSls1009Draws"] = referenceStats?.ReferenceFnvSls1009Draws ?? 0;
        fields["fnvSls1009Instances"] = referenceStats?.ReferenceFnvSls1009Instances ?? 0;
        fields["fnvSls1013Draws"] = referenceStats?.ReferenceFnvSls1013Draws ?? 0;
        fields["fnvSls1013Instances"] = referenceStats?.ReferenceFnvSls1013Instances ?? 0;
        fields["placedLightCount"] = referenceStats?.ReferencePlacedLightCount ?? 0;
        fields["fnvClassicBasicLightingEnabled"] =
            referenceStats?.ReferenceFnvClassicBasicLightingEnabled ?? false;
        fields["fnvClassicBasicFallbackDraws"] =
            referenceStats?.ReferenceFnvClassicBasicFallbackDraws ?? 0;
        fields["fnvClassicBasicFallbackInstances"] =
            referenceStats?.ReferenceFnvClassicBasicFallbackInstances ?? 0;
        fields["fnvClassicBasicFallbackReason"] =
            referenceStats?.ReferenceFnvClassicBasicFallbackReason;
        fields["fnvActiveAdtBaseDraws"] =
            referenceStats?.ReferenceFnvActiveAdtBaseDraws ?? 0;
        fields["fnvActiveAdtBaseInstances"] =
            referenceStats?.ReferenceFnvActiveAdtBaseInstances ?? 0;
        fields["fnvActiveAdtBaseVertexColorDraws"] =
            referenceStats?.ReferenceFnvActiveAdtBaseVertexColorDraws ?? 0;
        fields["fnvActiveAdtBaseVertexColorInstances"] =
            referenceStats?.ReferenceFnvActiveAdtBaseVertexColorInstances ?? 0;
        fields["fnvActiveAdtBaseEnabled"] =
            referenceStats?.ReferenceFnvActiveAdtBaseEnabled ?? false;
        fields["fnvActiveAdtBaseFallbackDraws"] =
            referenceStats?.ReferenceFnvActiveAdtBaseFallbackDraws ?? 0;
        fields["fnvActiveAdtBaseFallbackInstances"] =
            referenceStats?.ReferenceFnvActiveAdtBaseFallbackInstances ?? 0;
        fields["fnvActiveAdtBaseFallbackReason"] =
            referenceStats?.ReferenceFnvActiveAdtBaseFallbackReason;
        fields["particleOwners"] = referenceStats?.ReferenceLiveParticleOwners ?? 0;
        fields["particleCount"] = referenceStats?.ReferenceLiveParticleParticles ?? 0;
        fields["particleDraws"] = referenceStats?.ReferenceLiveParticleDraws ?? 0;
        fields["particleFallbacks"] = referenceStats?.ReferenceLiveParticleFallbacks ?? 0;
        fields["particleUploadBytes"] = referenceStats?.ReferenceLiveParticleUploadBytes ?? 0;
        fields["particleUvFrame"] = referenceStats?.ReferenceLiveParticleUvFrame ?? -1;
        fields["particleAtlasFrames"] = referenceStats?.ReferenceLiveParticleAtlasFrameCount ?? 0;
        fields["particleAuthoredCapacity"] = referenceStats?.ReferenceLiveParticleAuthoredCapacity ?? 0;
        fields["particleRenderedCount"] = referenceStats?.ReferenceParticleRenderedCount ?? 0;
        fields["materialAlphaControllerDraws"] =
            referenceStats?.ReferenceMaterialAlphaControllerDraws ?? 0;
        fields["materialAlphaControllerMinimum"] =
            referenceStats?.ReferenceMaterialAlphaControllerMinimum ?? 0f;
        fields["materialAlphaControllerMaximum"] =
            referenceStats?.ReferenceMaterialAlphaControllerMaximum ?? 0f;
        fields["particleSystems"] = referenceStats?.ReferenceParticleSystems
            .Select(system => new Dictionary<string, object?>
            {
                ["blockIndex"] = system.BlockIndex,
                ["sourceType"] = system.SourceTypeName,
                ["support"] = system.Support,
                ["diffuseTexture"] = system.DiffuseTexture,
                ["capacity"] = system.Capacity,
                ["renderedCount"] = system.RenderedCount,
                ["uvFrame"] = system.UvFrame,
                ["atlasFrameCount"] = system.AtlasFrameCount,
                ["seed"] = system.DeterministicSeed,
                ["seedHex"] = $"0x{system.DeterministicSeed:X8}",
                ["emitterShape"] = system.EmitterShape,
                ["emitFrom"] = system.EmitFrom,
                ["velocityType"] = system.VelocityType,
                ["orderedModifiers"] = system.OrderedModifiers,
                ["liveFrame"] = system.LiveFrame,
                ["fallbackReason"] = system.FallbackReason
            }).ToArray() ?? [];
        string? particleTelemetryUnavailableReason;
        if (referenceStats is null)
        {
            particleTelemetryUnavailableReason = "reference rendering was disabled or unavailable for this capture";
        }
        else if (referenceStats.ReferenceLiveParticleOwners == 0)
        {
            particleTelemetryUnavailableReason = "no visible particle-system owner reached the reference draw lists";
        }
        else
        {
            particleTelemetryUnavailableReason = null;
        }

        fields["particleTelemetryUnavailableReason"] = particleTelemetryUnavailableReason;

        fields["waterProfile"] = WaterProfile.ForGame(game).ShaderVariant.ToString();
        fields["waterPipeline"] = waterStats?.WaterPipeline ?? "not-rendered";
        // Which reflection source the water actually sampled. This existed as a silent live-only
        // divergence: captures cleared the binding and fell back to the gradient, so a reflection
        // artefact reported with a pose could never be reproduced from that pose.
        string waterReflectionSource;
        if (!_captureWaterReflectionBound)
        {
            waterReflectionSource = "gradient-standin";
        }
        else
        {
            waterReflectionSource = _captureWaterReflectionScene ? "planar-rt-scene" : "planar-rt-sky";
        }

        fields["waterReflection"] = waterReflectionSource;
        fields["waterDraws"] = waterStats?.WaterDraws ?? 0;
        // Placeable-water (PWAT) surfaces that streamed in as authored NIF geometry. Zero at a pose
        // that should have a pond is the signature of the base record never resolving a MODL — the
        // reference is dropped before it ever reaches the water renderer, so no other counter moves.
        fields["nifWaterPlanes"] = waterStats is not null
            ? _references?.NifWaterPlanes.Count ?? 0
            : 0;
        fields["waterRecordFormId"] = waterSelection.WaterFormId;
        fields["waterRecordFormIdHex"] = waterSelection.WaterFormId is { } activeWaterFormId
            ? $"0x{activeWaterFormId:X8}"
            : null;
        fields["waterRecordEditorId"] = waterRecord?.EditorId;
        fields["waterRecordSource"] = waterSelection.SourceTelemetry;
        fields["waterRecordCellFormId"] = waterSelection.CellFormId;
        fields["waterRecordCellFormIdHex"] = waterSelection.CellFormId is { } waterCellFormId
            ? $"0x{waterCellFormId:X8}"
            : null;
        fields["waterRecordWorldspaceFormId"] = waterSelection.WorldspaceFormId;
        fields["waterSupplyingWorldspaceFormId"] = waterSelection.WorldWater?.SourceFormId;
        fields["waterWorldRouteStatus"] = waterSelection.WorldWater?.Status;
        fields["waterWorldRoutePath"] = waterSelection.WorldWater?.Path;
        fields["waterWorldDefaultHeight"] = waterSelection.WorldWater?.Height;
        fields["waterWorldDeclaredTypeFormId"] = waterSelection.WorldWater?.WaterFormId;
        string? waterRecordUnavailableReason = null;
        if (waterRecord is null)
        {
            waterRecordUnavailableReason = interior is not null
                ? "the active CELL has no retained, resolvable XCWT WATR"
                : "neither the camera CELL XCWT nor active WRLD NAM2 resolves in the retained water index";
        }

        fields["waterRecordUnavailableReason"] = waterRecordUnavailableReason;
        fields["waterTechnique"] = waterStats?.WaterTechnique;
        string? waterTechniqueUnavailableReason;
        if (waterStats is null)
        {
            waterTechniqueUnavailableReason = "water rendering was disabled or unavailable for this capture";
        }
        else if (waterStats.WaterTechnique is null)
        {
            waterTechniqueUnavailableReason = waterStats.WaterDraws == 0
                ? "no water surface reached the draw path"
                : "the renderer did not retain a selected water technique";
        }
        else
        {
            waterTechniqueUnavailableReason = null;
        }

        fields["waterTechniqueUnavailableReason"] = waterTechniqueUnavailableReason;
        fields["waterMaps"] = waterStats is null
            ? Array.Empty<Dictionary<string, object?>>()
            : Enumerable.Range(0, waterStats.WaterMapPaths.Count)
                .Select(i => new Dictionary<string, object?>
                {
                    ["role"] = i < waterStats.WaterMapRoles.Count
                        ? waterStats.WaterMapRoles[i]
                        : "unclassified",
                    ["path"] = waterStats.WaterMapPaths[i],
                    ["resolved"] = i < waterStats.WaterMapResolved.Count &&
                                   waterStats.WaterMapResolved[i]
                }).ToArray();
        fields["waterAnimationFrame"] = waterStats?.WaterAnimationFrame;
        fields["waterAnimationFps"] = waterStats?.WaterAnimationFps;
        fields["waterAnimationSeconds"] = waterStats?.WaterAnimationSeconds;
        fields["waterNoisePrepassUsed"] = waterStats?.WaterNoisePrepassUsed;
        // Host binding state for the explicit synthetic probe, not a GPU observation or retail
        // simulation verdict. A neutral-zero probe is bound/route-enabled with no contribution.
        fields["waterOblivionDisplacementDiagnosticSource"] = _water?.OblivionDisplacementDiagnosticSource;
        fields["waterOblivionDisplacementSourceBound"] = _water?.OblivionDisplacementSourceBound ?? false;
        fields["waterOblivionDisplacementRouteEnabled"] = _water?.OblivionDisplacementRouteEnabled ?? false;
        fields["waterOblivionDisplacementHasContribution"] = _water?.OblivionDisplacementHasContribution ?? false;
        fields["waterOblivionDisplacementBlendRadius"] = _water?.OblivionDisplacementBlendRadius ?? 0f;
        fields["waterOblivionDisplacementBlendAmount"] = _water?.OblivionDisplacementBlendAmount ?? 0f;
        fields["waterTelemetryUnavailableReason"] = waterStats is null
            ? "water rendering was disabled or unavailable for this capture"
            : waterStats.WaterTelemetryUnavailableReason;
        string? waterAnimationUnavailableReason;
        if (waterStats is null)
        {
            waterAnimationUnavailableReason = "water rendering was disabled or unavailable for this capture";
        }
        else if (waterStats.WaterAnimationFrame >= 0)
        {
            waterAnimationUnavailableReason = null;
        }
        else if (waterStats.WaterDraws == 0)
        {
            waterAnimationUnavailableReason = "no water surface was drawn; no animation frame was sampled";
        }
        else if (WaterProfile.ForGame(game).SurfaceFrameFps <= 0f)
        {
            waterAnimationUnavailableReason = "the active water profile has no legacy frame animation";
        }
        else
        {
            waterAnimationUnavailableReason = "no resolved legacy water frame set was supplied to the renderer";
        }

        fields["waterAnimationUnavailableReason"] = waterAnimationUnavailableReason;

        fields["speedTreeWind"] = referenceStats is null
            ? null
            : new Dictionary<string, object?>
            {
                ["strength"] = referenceStats.ReferenceSpeedTreeWindStrength,
                ["rockAmount"] = referenceStats.ReferenceSpeedTreeRockAmount,
                ["rockPhase"] = referenceStats.ReferenceSpeedTreeRockPhase,
                ["rustleAmount"] = referenceStats.ReferenceSpeedTreeRustleAmount,
                ["rustlePhase"] = referenceStats.ReferenceSpeedTreeRustlePhase,
                ["animationSeconds"] = referenceStats.ReferenceSpeedTreeAnimationSeconds
            };
        fields["fo4BendableSplineWindSupported"] =
            referenceStats?.ReferenceFo4BendableSplineWindSupported;
        if (referenceStats is not { ReferenceFo4BendableSplineWindSupported: true })
        {
            fields["fo4BendableSplineWind"] = null;
        }
        else
        {
            fields["fo4BendableSplineWind"] =
                new Dictionary<string, object?>
                {
                    ["animationsEnabled"] =
                        referenceStats.ReferenceFo4BendableSplineAnimationsEnabled,
                    ["draws"] = referenceStats.ReferenceFo4BendableSplineWindDraws,
                    ["instances"] = referenceStats.ReferenceFo4BendableSplineWindInstances,
                    ["normalizedSpeed"] =
                        referenceStats.ReferenceFo4BendableSplineNormalizedSpeed,
                    ["speedSource"] = _windStrength is null
                        ? "weather"
                        : "manual-override",
                    ["normalizedTurbulence"] =
                        referenceStats.ReferenceFo4BendableSplineNormalizedTurbulence,
                    ["direction"] = new[]
                    {
                        referenceStats.ReferenceFo4BendableSplineDirectionX,
                        referenceStats.ReferenceFo4BendableSplineDirectionY
                    },
                    ["directionRadians"] =
                        referenceStats.ReferenceFo4BendableSplineDirectionRadians,
                    ["directionRangeDegrees"] = splineWeatherWind.DirectionRangeDegrees,
                    ["directionSelection"] = splineWeatherWind.DirectionSelection.ToString(),
                    ["animationSeconds"] =
                        referenceStats.ReferenceFo4BendableSplineAnimationSeconds,
                    ["packedTimer"] = referenceStats.ReferenceFo4BendableSplinePackedTimer,
                    ["flexibilityMinimum"] =
                        referenceStats.ReferenceFo4BendableSplineFlexibilityMinimum,
                    ["flexibilityMaximum"] =
                        referenceStats.ReferenceFo4BendableSplineFlexibilityMaximum,
                    ["windVectorAtMinimumFlexibility"] = new[]
                    {
                        referenceStats.ReferenceFo4BendableSplineDirectionRadians,
                        referenceStats.ReferenceFo4BendableSplineFlexibilityMinimum,
                        referenceStats.ReferenceFo4BendableSplinePackedTimer,
                        referenceStats.ReferenceFo4BendableSplinePackedTimer
                    },
                    ["windVectorAtMaximumFlexibility"] = new[]
                    {
                        referenceStats.ReferenceFo4BendableSplineDirectionRadians,
                        referenceStats.ReferenceFo4BendableSplineFlexibilityMaximum,
                        referenceStats.ReferenceFo4BendableSplinePackedTimer,
                        referenceStats.ReferenceFo4BendableSplinePackedTimer
                    },
                    ["windVectorEx"] = new[]
                    {
                        referenceStats.ReferenceFo4BendableSplineMinimumSpeedWorldUnits,
                        referenceStats.ReferenceFo4BendableSplineMaximumSpeedWorldUnits,
                        referenceStats.ReferenceFo4BendableSplineFrequency,
                        0f
                    },
                    ["unavailableReason"] =
                        referenceStats.ReferenceFo4BendableSplineWindDraws == 0
                            ? "no generated wind-spline color draw was submitted"
                            : null
                };
        }

        fields["tallGrassWindSupported"] =
            referenceStats?.ReferenceTallGrassWindSupported;
        if (referenceStats is not { ReferenceTallGrassWindSupported: true })
        {
            fields["tallGrassWind"] = null;
        }
        else
        {
            fields["tallGrassWind"] = new Dictionary<string, object?>
            {
                ["animationsEnabled"] = referenceStats.ReferenceTallGrassAnimationsEnabled,
                ["normalizedStrength"] = referenceStats.ReferenceTallGrassNormalizedStrength,
                ["magnitudeWorldUnits"] = referenceStats.ReferenceTallGrassMagnitudeWorldUnits,
                ["direction"] = new Dictionary<string, object?>
                {
                    ["x"] = referenceStats.ReferenceTallGrassDirectionX,
                    ["y"] = referenceStats.ReferenceTallGrassDirectionY
                },
                ["animationSeconds"] = referenceStats.ReferenceTallGrassAnimationSeconds,
                ["instancedDraws"] = referenceStats.ReferenceTallGrassInstancedDraws,
                ["instancedInstances"] = referenceStats.ReferenceTallGrassInstancedInstances,
                ["directDraws"] = referenceStats.ReferenceTallGrassDirectDraws,
                ["directInstances"] = referenceStats.ReferenceTallGrassDirectInstances,
                ["shadowDraws"] = referenceStats.ReferenceTallGrassShadowDraws,
                ["shadowInstances"] = referenceStats.ReferenceTallGrassShadowInstances,
                ["waveMultiplierMin"] = referenceStats.ReferenceTallGrassWaveMultiplierDistinctCount > 0
                    ? referenceStats.ReferenceTallGrassWaveMultiplierMinimum
                    : null,
                ["waveMultiplierMax"] = referenceStats.ReferenceTallGrassWaveMultiplierDistinctCount > 0
                    ? referenceStats.ReferenceTallGrassWaveMultiplierMaximum
                    : null,
                ["waveMultiplierDistinctCount"] =
                    referenceStats.ReferenceTallGrassWaveMultiplierDistinctCount,
                ["temporalPhaseRadiansMin"] = referenceStats.ReferenceTallGrassWaveMultiplierDistinctCount > 0
                    ? referenceStats.ReferenceTallGrassTemporalPhaseRadiansMinimum
                    : null,
                ["temporalPhaseRadiansMax"] = referenceStats.ReferenceTallGrassWaveMultiplierDistinctCount > 0
                    ? referenceStats.ReferenceTallGrassTemporalPhaseRadiansMaximum
                    : null
            };
        }

        // Below-water transparency split: how many blended submeshes were reordered ahead of the
        // water surface, out of how many candidates, at what plane. A zero here with water on screen
        // is the signature of the split being gated off — how it went unnoticed outdoors before.
        if (referenceStats is null || _references is null)
        {
            fields["belowWaterBlendPartition"] = null;
        }
        else
        {
            // NaN is the "nothing was submerged / no split ran" sentinel and is not representable in
            // JSON — emit null rather than throwing away the whole capture on a serializer error.
            var partitionSurface = _references.LastBelowWaterPartitionPlane;
            fields["belowWaterBlendPartition"] = new Dictionary<string, object?>
            {
                ["belowWaterDraws"] = _references.LastBelowWaterBlendedDraws,
                ["candidates"] = _references.LastPartitionedBlendedCandidates,
                ["meanSurfaceHeight"] = float.IsFinite(partitionSurface) ? partitionSurface : null,
                // Complement partition: draws issued after the final water drain because no queued
                // surface can occlude them. Zero with visible water and smoke on screen means the
                // above-all-water split did not run — the same signature that hid the below split.
                ["aboveAllWaterDraws"] = _references.LastAboveWaterBlendedDraws
            };
        }

        // The detail receipt (design PERF-PRESETS 4, PERF-SECTION 6): the values this view's reference pipeline was built
        // with, the instance the live frame drew with (never resolved again here), written by the function render world
        // prints with, plus the draw distance and the two memory budgets. _resolvedViewerDetail is set before the
        // pipeline is known to exist and is not cleared when it is disposed, so the receipt is written only while a
        // reference pipeline exists; every field is null otherwise.
        if (_references is not null && _resolvedViewerDetail is { } detail)
        {
            foreach (var (name, value) in DetailReceipt.Fields(detail, _renderDistance,
                         _referenceMeshCache12?.DecodedMeshCacheByteBudget, _ringBuffer12?.BytesPerFrame))
            {
                fields[name] = value;
            }
        }
        else
        {
            foreach (var name in DetailReceipt.FieldNames)
            {
                fields[name] = null;
            }
        }

        fields["speedTreeRuntimeLodEnabled"] =
            referenceStats?.ReferenceSpeedTreeRuntimeLodEnabled;
        if (referenceStats is null)
        {
            fields["speedTreeLod"] = null;
        }
        else
        {
            fields["speedTreeLod"] = new Dictionary<string, object?>
            {
                ["branchInstances"] = referenceStats.ReferenceSpeedTreeBranchInstances,
                ["leafInstances"] = referenceStats.ReferenceSpeedTreeLeafInstances,
                ["billboardInstances"] = referenceStats.ReferenceSpeedTreeBillboardInstances,
                ["minimumLevel"] = referenceStats.ReferenceSpeedTreeMinimumLod >= 0
                    ? (int?)referenceStats.ReferenceSpeedTreeMinimumLod
                    : null,
                ["maximumLevel"] = referenceStats.ReferenceSpeedTreeMaximumLod >= 0
                    ? (int?)referenceStats.ReferenceSpeedTreeMaximumLod
                    : null
            };
        }

        string? speedTreeTelemetryUnavailableReason;
        if (referenceStats is null)
        {
            speedTreeTelemetryUnavailableReason = "reference rendering was disabled or unavailable for this capture";
        }
        else if (referenceStats.ReferenceSpeedTreeBranchInstances == 0 &&
                 referenceStats.ReferenceSpeedTreeLeafInstances == 0 &&
                 referenceStats.ReferenceSpeedTreeBillboardInstances == 0)
        {
            speedTreeTelemetryUnavailableReason = "no visible SpeedTree component reached the instanced draw path";
        }
        else
        {
            speedTreeTelemetryUnavailableReason = null;
        }

        fields["speedTreeTelemetryUnavailableReason"] = speedTreeTelemetryUnavailableReason;

        // Stream cost + loss, and the streaming-residency fields an A/B needs to REJECT a
        // confounded pair. A capture is only comparable to another capture when the same geometry
        // and textures were resident: at high render distances a fixed settle window can expire
        // with near terrain still streaming, and that alone repaints most of the frame — which is
        // indistinguishable from an ordering bug if you only look at a pixel count.
        fields["waterStream"] = waterStats is null
            ? null
            : new Dictionary<string, object?>
            {
                ["entries"] = waterStats.WaterStreamEntries,
                ["runs"] = waterStats.WaterStreamRuns,
                ["noisePrepasses"] = waterStats.WaterStreamNoisePrepasses,
                ["droppedEntries"] = waterStats.WaterStreamDroppedEntries,
                ["noiseSlotOverflows"] = waterStats.WaterNoiseSlotOverflows
            };
        fields["residency"] = new Dictionary<string, object?>
        {
            ["terrainQuadrantDraws"] = terrainStats?.TerrainQuadrantDraws,
            // Non-zero means a terrain cell was silently skipped on a ring failure, which leaves
            // pixels with NO opaque depth writer — those linearize to the far plane and drive the
            // water shader's corrected-depth lanes to "deep", i.e. fully opaque. Any A/B pair
            // where this differs is measuring streaming luck, not rendering.
            ["terrainDrawsTruncated"] = terrainStats?.TerrainDrawsTruncated,
            ["texturePendingResolves"] = referenceStats?.TexturePendingResolves,
            ["referenceMeshMissing"] = referenceStats?.ReferenceMeshMissing
        };

        // Fog lane for the horizon-seam A/B: skyHorizon (the dome's row-0 color, logged by the
        // "[Capture] atmo" line) versus fogColor at fogAtFar coverage is the seam magnitude as a
        // number instead of a screenshot judgment. fogAtFar mirrors fog.hlsli FogAmountAtDistance
        // at dist == fogFar: q saturates to 1 there, so only the FNAM max-opacity cap lowers it.
        var fogRange = MathF.Max(atmo.FogFar - atmo.FogNear, 1f);
        var fogQAtFar = Math.Clamp((atmo.FogFar - atmo.FogNear) / fogRange, 0f, 1f);
        var fogAtFar = MathF.Min(
            MathF.Pow(fogQAtFar, MathF.Max(atmo.FogPower, 0.01f)),
            Math.Clamp(atmo.FogMaxOpacity, 0f, 1f));
        fields["fog"] = new Dictionary<string, object?>
        {
            ["color"] = Vec3(atmo.FogColor),
            ["farColor"] = Vec3(atmo.FogFarColor),
            ["near"] = atmo.FogNear,
            ["far"] = atmo.FogFar,
            ["power"] = atmo.FogPower,
            ["amountAtFar"] = fogAtFar
        };

        RendererProfilerTrace.Event("capture-state", fields);
        Log.Info(
            "[Capture] parity particles={0}/{1} uvFrame={2}/{3} liveDraws={4} fallbacks={5} upload={6}B " +
            // waterTechnique distinguishes the scene-depth branches from the no-depth fallback, which
            // returns fully opaque and reads much darker — indistinguishable from a shading bug
            // without it.
            "water={7}/{8} draws={9} nifPlanes={24} technique={10} reflection={23} " +
            "belowWaterBlends={11}/{12}@{13} aboveWaterBlends={25} " +
            // stream: entries queued / runs drawn / noise prepasses, then DROPPED — dropped > 0 is
            // always a defect (the drain died mid-frame and nearer water never rendered).
            "stream={14}e/{15}r/{16}p dropped={17} noiseOverflow={22} " +
            // residency: compare these across an A/B pair BEFORE comparing pixels. truncated > 0
            // means terrain cells were skipped, which alone turns water opaque.
            "residency=q{18}/truncated{19}/texPend{20}/meshMissing{21} " +
            // fog: the terrain converges to fogColor with fogAtFar coverage at the fog far plane,
            // so |skyHorizon - fogColor| * fogAtFar is the horizon-seam magnitude in the log.
            "fogColor={26} fogNear={27} fogFar={28} fogPower={29} fogAtFar={30} " +
            // decals: drawn / still looking for their surface / looked and met nothing.
            "decals={31}/{32}/{33}",
            fields["particleCount"], fields["particleAuthoredCapacity"],
            fields["particleUvFrame"], fields["particleAtlasFrames"],
            fields["particleDraws"], fields["particleFallbacks"], fields["particleUploadBytes"],
            fields["waterProfile"], fields["waterPipeline"], fields["waterDraws"],
            fields["waterTechnique"] ?? "n/a",
            referenceStats is not null ? _references?.LastBelowWaterBlendedDraws : null,
            referenceStats is not null ? _references?.LastPartitionedBlendedCandidates : null,
            // NaN = nothing classified as submerged this frame; "none" reads better than "NaN" and
            // keeps zero meaning "not splitting" rather than "split ran and found nothing".
            referenceStats is not null && _references is not null &&
            float.IsFinite(_references.LastBelowWaterPartitionPlane)
                ? _references.LastBelowWaterPartitionPlane.ToString("0.#", CultureInfo.InvariantCulture)
                : "none",
            waterStats?.WaterStreamEntries, waterStats?.WaterStreamRuns,
            waterStats?.WaterStreamNoisePrepasses, waterStats?.WaterStreamDroppedEntries,
            terrainStats?.TerrainQuadrantDraws, terrainStats?.TerrainDrawsTruncated,
            referenceStats?.TexturePendingResolves, referenceStats?.ReferenceMeshMissing,
            waterStats?.WaterNoiseSlotOverflows,
            fields["waterReflection"],
            fields["nifWaterPlanes"],
            referenceStats is not null ? _references?.LastAboveWaterBlendedDraws : null,
            string.Create(CultureInfo.InvariantCulture,
                $"({atmo.FogColor.X:0.00},{atmo.FogColor.Y:0.00},{atmo.FogColor.Z:0.00})"),
            atmo.FogNear.ToString("0.#", CultureInfo.InvariantCulture),
            atmo.FogFar.ToString("0.#", CultureInfo.InvariantCulture),
            atmo.FogPower.ToString("0.##", CultureInfo.InvariantCulture),
            fogAtFar.ToString("0.###", CultureInfo.InvariantCulture),
            _references?.PlacedDecalsDrawn, _references?.PlacedDecalsSearching, _references?.PlacedDecalsWithoutSurface);
    }
}
