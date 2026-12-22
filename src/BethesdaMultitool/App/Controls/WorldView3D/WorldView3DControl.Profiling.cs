using System.Diagnostics;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool;

public sealed partial class WorldView3DControl
{
    /// <summary>
    ///     Padding added around an interior's placed-object spread, as a fraction of its longer
    ///     side. Object POSITIONS are origins, not extents, so a wall panel anchored on the
    ///     bounding edge would be half outside an unpadded frame.
    /// </summary>
    private const float InteriorFrameMarginFraction = 0.12f;

    /// <summary>
    ///     Floor for the interior frame margin, in world units, so a cell whose objects are nearly
    ///     coincident still frames a non-degenerate rectangle (the ortho projection needs a
    ///     positive span) at roughly one room's worth of context.
    /// </summary>
    private const float MinInteriorFrameMargin = 256f;

    /// <summary>
    ///     Number of the first frame presented after the current scene selection became ready; 0 until then. Reset by
    ///     <see cref="BeginSceneSelection" />.
    /// </summary>
    private long _sceneFirstPresentedFrame;

    /// <summary>
    ///     Post-Present <see cref="Stopwatch" /> timestamp of <see cref="_sceneFirstPresentedFrame" />; 0 until the current
    ///     scene selection has presented a frame. Reset by <see cref="BeginSceneSelection" />.
    /// </summary>
    private long _sceneFirstPresentedTimestamp;

    /// <summary>
    ///     <see cref="Stopwatch" /> timestamp at which <see cref="MarkSceneSelectionReady" /> marked the current scene
    ///     selection ready (its cell grid built, its camera framed, its atmosphere refreshed); 0 until then. Reset by
    ///     <see cref="BeginSceneSelection" />.
    /// </summary>
    private long _sceneReadyTimestamp;

    /// <summary>
    ///     The armed live back-buffer readback (BethesdaRendererProfiler <c>--profile-end-backbuffer</c>), or null, as on
    ///     every ordinary frame. Owned by the UI thread until the frame that records its copy hands it to its worker.
    /// </summary>
    private GpuBackBufferReadback12? _profilerBackBufferReadback;

    /// <summary>
    ///     The pinned animation clock of the armed readback (<c>--profile-end-backbuffer-clock</c>); unarmed, every frame
    ///     runs the live clocks.
    /// </summary>
    private readonly ProfilerBackBufferClock _profilerBackBufferClock = new();

    /// <summary>
    ///     The live frame's entry snapshot for the inherited-state trace, held until the frame's exit snapshot is read.
    /// </summary>
    private InheritedStateSnapshot _liveInheritedStateOnEnter;

    /// <summary>The last traced live entry and exit snapshots; the live frame traces only when either changes.</summary>
    private (InheritedStateSnapshot Enter, InheritedStateSnapshot Exit)? _lastTracedLiveInheritedState;

    /// <summary>
    ///     Set by the first failed trace write; the trace then stays silent, so a render body never sees its failure.
    /// </summary>
    private bool _inheritedStateTraceFailed;

    // Profiler-driving surface --------------------------------------------------------------

    internal long Profiler_FrameIndex => _profileFrameIndex;

    /// <summary>
    ///     Profiler hook: the current scene selection's load stamps, for the profiler's <c>scene-load</c> events. Both
    ///     timestamps are raw <see cref="Stopwatch" /> timestamps, 0 until reached: the ready point
    ///     (<see cref="MarkSceneSelectionReady" />) and the first frame presented after it. A new selection
    ///     (<see cref="BeginSceneSelection" />) clears them and advances <c>Generation</c>, so stamps can never be
    ///     attributed to a scene other than the one they were taken for.
    /// </summary>
    internal (int Generation, long ReadyTimestamp, long FirstPresentedFrame, long FirstPresentedTimestamp)
        Profiler_SceneLoadStamps =>
        (_sceneSelectionGeneration, _sceneReadyTimestamp, _sceneFirstPresentedFrame, _sceneFirstPresentedTimestamp);

    /// <summary>
    ///     Profiler hook: true once the asynchronously-selected worldspace has built its spatial
    ///     index and, for the WastelandNVHeavy stress scene, applied the deterministic bookmark.
    ///     <see cref="LoadData" /> returns before the selection handler resumes after its UI yield,
    ///     so starting a timed profile before this point races the centroid reset against the
    ///     stress bookmark and can benchmark different camera positions across identical runs.
    /// </summary>
    internal bool Profiler_IsSceneReady =>
        _spatialIndex is not null &&
        _sceneReadyGeneration == _sceneSelectionGeneration &&
        (_selectedInterior is not null || !IsWastelandNvHeavyStressScene() || _stressBookmarkApplied);

    internal RendererProfilerCameraPose Profiler_CameraPose =>
        new(_camera.Position, _camera.Yaw, _camera.Pitch, _renderDistance);

    internal float Profiler_CameraFarPlane => _camera.FarPlane;

    /// <summary>
    ///     The live viewer's interaction floor. Capture telemetry exposes this beside any explicit
    ///     bounded local radius so a subminimum evidence frame cannot be mistaken for the normal
    ///     interactive scene scope.
    /// </summary>
    internal static float Profiler_InteractiveMinimumRenderDistanceCells => MinRenderDistanceCells;

    /// <summary>
    ///     Exact D3D12 surface size used by scored live frames. Layout dimensions are expressed in
    ///     device-independent pixels and cannot prove that a post-profile capture used the benchmark
    ///     viewport at non-100% DPI, so the profiler reads the swap-chain surface itself.
    /// </summary>
    internal (int Width, int Height)? Profiler_ViewportPixelSize =>
        _surface12 is { Width: > 0, Height: > 0 } surface
            ? (checked((int)surface.Width), checked((int)surface.Height))
            : null;

    /// <summary>
    ///     Profiler hook: the loaded worldspace's cell-edge size in world units. The harness takes its
    ///     span/distance arguments in CELLS and previously converted them with the hard-coded
    ///     <c>WorldGridConstants.CellSize</c>, which is 40.96× too large on Starfield (100-unit cells) —
    ///     so every headless measurement was taken at a different distance than it reported. Convert
    ///     through this instead.
    /// </summary>
    internal float Profiler_CellWorldSize => _cellSize;

    /// <summary>
    ///     The terrain stats the profiler reads: the Fallout 76 ground grids' when the last live frame drew them (the
    ///     near terrain did not run in that frame, addendum B9.6), else the near terrain's.
    /// </summary>
    internal WorldRenderStats? Profiler_TerrainStats => _terrainClipmapLiveFrameDrawn
        ? _terrainClipmap?.LastStats.Snapshot()
        : _terrain?.LastStats.Snapshot();
    internal WorldRenderStats? Profiler_ReferenceStats => _references?.LastStats.Snapshot();

    /// <summary>
    ///     Model paths the reference renderer could not resolve in its last pass — the identities
    ///     behind the <c>meshMissing</c> stat. Meaningful after streaming quiescence; mid-stream it
    ///     includes paths merely still decoding. Snapshot copy: the renderer clears and rebuilds the
    ///     backing list per resolve pass on its own cadence.
    /// </summary>
    internal IReadOnlyList<string> Profiler_LastMissingMeshPaths =>
        _references is { } refs ? [.. refs.LastFrameMissingMeshPaths] : [];

    internal WorldRenderStats? Profiler_WaterStats => _water?.LastStats.Snapshot();
    internal WorldRenderStats? Profiler_WireframeStats => _cellGrid?.LastStats.Snapshot();

    /// <summary>
    ///     Profiler hook: the FormId of the currently-selected exterior worldspace (null when an
    ///     unlinked-exterior / interior entry is selected). Lets the capture harness round-trip the
    ///     worldspace-sync parameter without switching.
    /// </summary>
    internal uint? Profiler_SelectedWorldspaceFormId =>
        _data is null ? null : GetSelectedWorldspaceFormId(_data);

    /// <summary>Profiler hook: number of exterior worldspaces (for the capture harness to iterate).</summary>
    internal int Profiler_ExteriorWorldspaceCount => _data?.Worldspaces.Count ?? 0;

    /// <summary>
    ///     Profiler hook: the live perspective vertical FOV in degrees, so the P-key pose can copy
    ///     it and a headless <c>--capture-frame</c> reproduces the SAME zoom/framing. Without this a capture
    ///     always renders at the 60° default and a non-default live FOV looked like a different angle.
    /// </summary>
    internal float Profiler_CameraFovDegrees => _camera.FovYRadians * (180f / MathF.PI);

    /// <summary>
    ///     Keeps cold-streaming frames out of a later settled benchmark window without pausing the
    ///     renderer that must do the warming. Called before the control is attached to the live
    ///     profiler window, so no aggregate can race ahead of the gate.
    /// </summary>
    internal void Profiler_PauseProfileWindow()
    {
        _profileWindowEnabled = false;
        _profileWindowStartFrame = long.MaxValue;
        _profileAccumulator.ResetForSceneLoad();
    }

    /// <summary>
    ///     Opens a new scored window at the next rendered frame. The completion clock itself keeps
    ///     running during warm-up, so that first admitted sample remains a true Present-to-Present
    ///     interval rather than a partial interval measured from this method call.
    /// </summary>
    internal long Profiler_BeginProfileWindow()
    {
        _profileAccumulator.ResetForSceneLoad();
        _profileWindowStartFrame = _profileFrameIndex + 1;
        _profileWindowEnabled = true;
        return _profileWindowStartFrame;
    }

    private bool IsProfileWindowFrame(long frameNumber) =>
        _profileWindowEnabled && frameNumber >= _profileWindowStartFrame;

    private void EmitCompletedGpuFrames()
    {
        if (_gpuTimestampProfiler12 is null || !RendererProfilerTrace.IsEnabled)
        {
            return;
        }

        while (_gpuTimestampProfiler12.TryCollectCompleted(out var timings))
        {
            // Always drain completed warm-up queries so the timestamp ring keeps advancing, but do
            // not let an old GPU result surface after the scored window opens a few CPU frames later.
            if (!IsProfileWindowFrame(timings.FrameNumber))
            {
                continue;
            }

            var fields = new Dictionary<string, object?>
            {
                ["frame"] = timings.FrameNumber,
                ["gpuFrameMs"] = timings.FrameMilliseconds,
                ["gpuTerrainMs"] = timings.TerrainMilliseconds,
                ["gpuReferencesMs"] = timings.ReferencesMilliseconds,
                ["gpuWaterMs"] = timings.WaterMilliseconds,
                ["gpuWireframeMs"] = timings.WireframeMilliseconds,
                ["gpuSkyMs"] = timings.SkyMilliseconds,
                ["gpuBlendedMs"] = timings.BlendedMilliseconds,
                ["gpuShadowMs"] = timings.ShadowMilliseconds,
                ["gpuResolveMs"] = timings.ResolveMilliseconds,
                // The residual. If this is not ~0 the frame still contains unmeasured GPU work — the
                // exact condition that hid a 43 ms shadow pass behind an otherwise plausible profile.
                ["gpuOtherMs"] = timings.OtherMilliseconds
            };
            for (var i = 0; i < Core.Formats.Nif.Rendering.D3D12.ShadowMapRenderer12.CascadeCount; i++)
            {
                var cascade = timings.Cascade(i);
                fields[$"gpuShadowC{i}RefMs"] = cascade.ReferencesMilliseconds;
                fields[$"gpuShadowC{i}TerrainMs"] = cascade.TerrainMilliseconds;
                // Near cascades only: the static-cache copy and the moving casters drawn over it.
                fields[$"gpuShadowC{i}CopyMs"] = cascade.CopyMilliseconds;
                fields[$"gpuShadowC{i}DynamicRefMs"] = cascade.DynamicReferencesMilliseconds;
            }

            // Timestamps belong to an earlier submission. The live refit masks now describe a different frame.
            timings.ShadowRefits.WriteTo(fields);
            RendererProfilerTrace.Event("gpu-frame", fields);
        }
    }

    private void EmitCompletedReferencePipelineStatistics()
    {
        if (_gpuReferencePipelineStatistics12 is null)
        {
            return;
        }

        while (_gpuReferencePipelineStatistics12.TryCollectCompleted(out var statistics))
        {
            // Readback is delayed by the submission fence, so the producing frame number is the
            // only valid profile-window identity. Always drain warm-up results; never relabel one
            // as the later CPU frame on which it became readable.
            if (!RendererProfilerTrace.IsEnabled || !IsProfileWindowFrame(statistics.FrameNumber))
            {
                continue;
            }

            RendererProfilerTrace.Event(
                "gpu-reference-pipeline-statistics",
                new Dictionary<string, object?>
                {
                    ["frame"] = statistics.FrameNumber,
                    ["iaPrimitives"] = statistics.IAPrimitives,
                    ["vsInvocations"] = statistics.VSInvocations,
                    ["psInvocations"] = statistics.PSInvocations
                });
        }
    }

    private void EmitFrameStall(
        FrameProfileSample sample,
        WorldRenderStats? terrain,
        WorldRenderStats? water,
        WorldRenderStats? wireframe,
        WorldRenderStats? references)
    {
        if (!IsProfileWindowFrame(sample.FrameNumber))
        {
            return;
        }

        Log.Warn(
            "3D stall frame={0} wall={1:0.00}ms threshold={2:0.00}ms terrain={3:0.00}ms refs={4:0.00}ms present={5:0.00}ms fence={6:0.00}ms body={7:0.00}ms",
            sample.FrameNumber,
            sample.TotalMilliseconds,
            _stallThresholdMilliseconds,
            sample.TerrainMilliseconds,
            sample.ReferencesMilliseconds,
            sample.PresentMilliseconds,
            sample.FenceWaitMilliseconds,
            sample.RenderBodyMilliseconds);

        var fields = BuildFrameFields(sample);
        fields["thresholdMs"] = _stallThresholdMilliseconds;
        AddStats(fields, "terrain.", terrain);
        AddStats(fields, "water.", water);
        AddStats(fields, "wire.", wireframe);
        AddStats(fields, "refs.", references);
        RendererProfilerTrace.Event("frame-stall", fields);
    }

    private Dictionary<string, object?> BuildFrameFields(FrameProfileSample sample)
    {
        var fields = RendererProfilerTrace.CameraPoseFields(Profiler_CameraPose);
        fields["frame"] = sample.FrameNumber;
        fields["frameMs"] = sample.TotalMilliseconds;
        fields["renderBodyMs"] = sample.RenderBodyMilliseconds;
        fields["controllerMs"] = sample.ControllerMilliseconds;
        fields["beginFrameMs"] = sample.BeginFrameMilliseconds;
        fields["fenceWaitMs"] = sample.FenceWaitMilliseconds;
        fields["acquireMs"] = sample.AcquireMilliseconds;
        fields["clearMs"] = sample.ClearSetupMilliseconds;
        fields["cameraMs"] = sample.CameraMilliseconds;
        fields["terrainMs"] = sample.TerrainMilliseconds;
        fields["referencesMs"] = sample.ReferencesMilliseconds;
        fields["waterMs"] = sample.WaterMilliseconds;
        fields["wireframeMs"] = sample.WireframeMilliseconds;
        fields["shadowCpuMs"] = sample.ShadowMilliseconds;
        fields["endFrameMs"] = sample.EndFrameMilliseconds;
        fields["presentMs"] = sample.PresentMilliseconds;
        fields["hudMs"] = sample.HudMilliseconds;
        fields["visibleTerrain"] = sample.VisibleTerrain;
        fields["visibleReferences"] = sample.VisibleReferences;
        fields["visibleWater"] = sample.VisibleWater;
        fields["visibleWireframe"] = sample.VisibleWireframe;
        fields["totalCells"] = sample.TotalCells;
        fields["renderDistanceCells"] = sample.RenderDistanceCells;
        fields["requestedRenderDistanceCells"] = _fullDetailMemoryPolicy.RequestedCells;
        fields["effectiveRenderDistanceCells"] = sample.RenderDistanceCells;
        fields["adaptiveRenderDistance"] = _memoryDistanceAdaptationEnabled;
        fields["memoryDistanceLimited"] = _fullDetailMemoryPolicy.IsLimited;
        fields["memoryBudgetUnreachable"] = _memoryBudgetUnreachable;
        fields["viewportWidth"] = sample.ViewportWidth;
        fields["viewportHeight"] = sample.ViewportHeight;
        fields["descriptorCount"] = sample.DescriptorCount;
        fields["ringBytes"] = sample.RingBytes;
        fields["gcGen0"] = sample.GcGen0Collections;
        fields["gcGen1"] = sample.GcGen1Collections;
        fields["gcGen2"] = sample.GcGen2Collections;
        fields["gcPauseMs"] = sample.GcPauseMilliseconds;
        fields["managedMemoryBytes"] = sample.ManagedMemoryBytes;
        fields["allocatedBytes"] = sample.AllocatedBytes;
        // The camera's integration timestep. This is the quantity the reported motion "heartbeat" IS
        // — apparent speed is MoveSpeed x dt — yet no sink recorded it, so the symptom could only be
        // inferred from frame time. Captured before the pathological-delta clamp.
        fields["deltaSeconds"] = sample.DeltaSeconds;
        fields["shadowMode"] = _lastShadowMode.ToString();
        fields["shadowCascadeMask"] = _lastShadowCascadeMask;
        _lastShadowRefits.WriteTo(fields);
        // Near cascades whose static cache was refilled, and animated refreshes left untouched because nothing
        // in the cascade moved and its map already equalled the cache.
        fields["shadowStaticFillMask"] = _lastShadowStaticFillMask;
        fields["shadowUnchangedRefreshMask"] = _lastShadowUnchangedRefreshMask;
        // Refits spread over several frames: the cascades that drew a slice, those whose build finished, and the slice
        // drawn as [cascade, slice number from 1, slices in its build] ([-1, 0, 0] when none).
        fields["shadowSliceMask"] = _lastShadowSliceMask;
        fields["shadowSliceCompletedMask"] = _lastShadowSliceCompletedMask;
        fields["shadowSlice"] = new[] { _lastShadowSliceCascade, _lastShadowSliceNumber, _lastShadowSliceCount };
        fields["shadowDynamicDrawsByCascade"] = _lastShadowDynamicDrawsByCascade;
        fields["shadowCapturedBatchCount"] = _lastShadowDrawCount;
        // Compatibility alias retained for existing trace consumers. This is captured work before
        // cascade filtering, not a count of issued DrawIndexedInstanced calls.
        fields["shadowDrawCount"] = _lastShadowDrawCount;
        fields["shadowTerrainCellDraws"] = _lastShadowTerrainCellDraws;
        fields["shadowReferenceDrawsByCascade"] = _lastShadowReferenceDrawsByCascade;
        fields["shadowReferenceInstancesByCascade"] = _lastShadowReferenceInstancesByCascade;
        fields["diagnosticOmitFo4SplineShadows"] = _references?.OmitsFo4SplineShadows ?? false;
        fields["shadowOmittedSplineDrawsByCascade"] = _lastShadowOmittedSplineDrawsByCascade;
        fields["shadowOmittedSplineInstancesByCascade"] = _lastShadowOmittedSplineInstancesByCascade;
        fields["shadowSubmittedSplineDrawsByCascade"] = _lastShadowSubmittedSplineDrawsByCascade;
        fields["shadowSubmittedSplineInstancesByCascade"] = _lastShadowSubmittedSplineInstancesByCascade;
        fields["shadowTerrainCellDrawsByCascade"] = _lastShadowTerrainCellDrawsByCascade;
        return fields;
    }

    private static void AddStats(
        Dictionary<string, object?> fields,
        string prefix,
        WorldRenderStats? stats)
    {
        foreach (var item in RendererProfilerTrace.StatsFields(prefix, stats))
        {
            fields[item.Key] = item.Value;
        }
    }

    private void MaybeLogProfile(
        FrameProfileSample sample,
        WorldRenderStats? terrain,
        WorldRenderStats? water,
        WorldRenderStats? wireframe,
        WorldRenderStats? references)
    {
        if (!_profileLogging || !IsProfileWindowFrame(sample.FrameNumber))
        {
            return;
        }

        _profileAccumulator.Add(sample, terrain, water, wireframe, references);
        if (_profileAccumulator.TryFlush(_profileLogIntervalMilliseconds, out var message, out var aggregate))
        {
            var fields = new Dictionary<string, object?>(aggregate, StringComparer.Ordinal);
            foreach (var item in RendererProfilerTrace.CameraPoseFields(Profiler_CameraPose))
            {
                fields[item.Key] = item.Value;
            }

            // Resource gauges — the trajectory of these in the last log line(s) before a crash tells
            // which resource exhausted (the usual "crash with no cause" under sustained streaming):
            //   desc → bindless descriptor heap (texture-slot leak; capacity is the hard ceiling),
            //   vramMb used/budget → GPU memory (device removal once usage exceeds budget),
            //   managedMb → managed heap OOM (retained CPU buffers).
            // Appended to BOTH the JSONL event and the plain text log line so the GUI log alone suffices.
            var resourceGauge = "";
            if (_cbvSrvUavHeap12 is not null)
            {
                fields["persistentDescriptors"] = _cbvSrvUavHeap12.PersistentCount;
                fields["persistentDescriptorCapacity"] = _cbvSrvUavHeap12.PersistentCapacity;
                resourceGauge += string.Create(CultureInfo.InvariantCulture,
                    $" desc={_cbvSrvUavHeap12.PersistentCount}/{_cbvSrvUavHeap12.PersistentCapacity}");
            }

            var managedHeapMb = GC.GetTotalMemory(false) / (1024 * 1024);
            fields["managedHeapMb"] = managedHeapMb;
            resourceGauge += string.Create(CultureInfo.InvariantCulture, $" managedMb={managedHeapMb}");

            // Streamed texture births are charged before allocation and through actual release.
            // Keep DEFAULT and UPLOAD separate; pinned/synthetic textures are outside these counters.
            fields["streamedTextureDefaultBytes"] =
                (_referenceTextureCache12?.StreamedDefaultAllocationBytes ?? 0) +
                (_textureResolver12?.StreamedDefaultAllocationBytes ?? 0);
            fields["streamedTextureUploadBytes"] =
                (_referenceTextureCache12?.StreamedUploadAllocationBytes ?? 0) +
                (_textureResolver12?.StreamedUploadAllocationBytes ?? 0);
            fields["streamedTextureRetirementPending"] =
                _referenceTextureCache12?.StreamedRetirementPending == true ||
                _textureResolver12?.StreamedRetirementPending == true;
            fields["liveTextureAdmissionBlocked"] =
                _referenceTextureCache12?.LiveUploadAdmissionBlocked == true ||
                _textureResolver12?.LiveUploadAdmissionBlocked == true;

            // Read the frame loop's already-sampled reading rather than issuing a second DXGI query
            // here — and report the SIGNAL alongside the raw numbers, because the zone is what any
            // future decision is made from and a capture that showed only the instantaneous usage
            // could not explain why a decision was or was not taken.
            var videoMemory = _gpu12?.VideoMemory;
            if (videoMemory is { Supported: true })
            {
                var reading = videoMemory.Local.LastReading;
                var vramUsedMb = reading.CurrentUsageBytes / (1024 * 1024);
                var vramBudgetMb = reading.BudgetBytes / (1024 * 1024);
                fields["vramUsedMb"] = vramUsedMb;
                fields["vramBudgetMb"] = vramBudgetMb;
                fields["vramPeakUsedMb"] = videoMemory.Local.PeakUsageBytes / (1024 * 1024);
                fields["vramZone"] = videoMemory.Local.Zone.ToString();
                fields["vramUsageFraction"] = videoMemory.Local.UsageFraction;
                fields["vramNonLocalZone"] = videoMemory.NonLocal.Zone.ToString();
                fields["vramPollMicroseconds"] = videoMemory.LastPollMicroseconds;
                fields["vramBudgetChanges"] = videoMemory.BudgetChangeCount;
                resourceGauge += string.Create(CultureInfo.InvariantCulture,
                    $" vramMb={vramUsedMb}/{vramBudgetMb} vram={videoMemory.Local.Zone}");
            }

            // Process memory at the aggregate cadence, never per frame: private bytes (gate A's CPU-memory measure),
            // working set, both lifetime peaks and the managed heap, with the sample's own cost
            // (processMemorySampleMicroseconds) so a trace shows whether sampling touched the next frame's interval.
            var processMemory = RendererProcessMemorySampler.Sample();
            processMemory.AddTo(fields);
            if (processMemory is { PrivateBytes: { } privateBytes, WorkingSetBytes: { } workingSetBytes })
            {
                resourceGauge += string.Create(CultureInfo.InvariantCulture,
                    $" privateMb={privateBytes / (1024 * 1024)} wsMb={workingSetBytes / (1024 * 1024)}");
            }

            Log.Info(resourceGauge.Length > 0 ? message + " | res:" + resourceGauge : message);
            RendererProfilerTrace.Event("frame-aggregate", fields);
        }
    }

    private int BeginSceneSelection()
    {
        _sceneReadyGeneration = -1;
        // Even two worlds with identical counts need independent clean samples before reporting completion.
        _sceneSettlement = new SceneSettlementMonitor();
        RefreshLoadProgress();
        // A new selection is a new load: drop the previous selection's load stamps (Profiler_SceneLoadStamps).
        _sceneReadyTimestamp = 0;
        _sceneFirstPresentedFrame = 0;
        _sceneFirstPresentedTimestamp = 0;
        return unchecked(++_sceneSelectionGeneration);
    }

    private bool IsCurrentSceneSelection(int generation) =>
        generation == _sceneSelectionGeneration;

    private void MarkSceneSelectionReady(int generation)
    {
        if (IsCurrentSceneSelection(generation))
        {
            _sceneReadyGeneration = generation;
            // The profiler's scene-load "cell-grid-built" point. Every selection path builds its grid
            // (TryBuildCellGrid), frames its camera and refreshes its atmosphere before it gets here.
            if (_sceneReadyTimestamp == 0)
            {
                _sceneReadyTimestamp = Stopwatch.GetTimestamp();
            }
        }
    }

    /// <summary>
    ///     Latches the first frame presented after the current scene selection became ready (the profiler's scene-load
    ///     "first-presented-frame"). The frame loop calls it with the post-Present completion timestamp; once latched it
    ///     costs one comparison per frame. The frame loop and every selection path run on the UI thread, so a latched
    ///     frame was recorded entirely after the ready point.
    /// </summary>
    private void LatchSceneFirstPresentedFrame(long frameNumber, long presentedTimestamp)
    {
        if (_sceneFirstPresentedTimestamp != 0 || _sceneReadyTimestamp == 0 || !Profiler_IsSceneReady)
        {
            return;
        }

        _sceneFirstPresentedFrame = frameNumber;
        _sceneFirstPresentedTimestamp = presentedTimestamp;
    }

    /// <summary>
    ///     Profiler hook: FormId + world-space centroid (north-Y) + name of exterior worldspace
    ///     <paramref name="index" />, so the capture harness can target a specific worldspace and verify
    ///     the top-down sync switches to it. Null when the index is out of range or has no placed cells.
    /// </summary>
    internal (uint FormId, float CenterX, float CenterY, string Name)? Profiler_GetWorldspaceCenter(int index)
    {
        if (_data is null || index < 0 || index >= _data.Worldspaces.Count) return null;
        var ws = _data.Worldspaces[index];
        long sumX = 0, sumY = 0, n = 0;
        foreach (var c in ws.Cells)
        {
            if (c.GridX is int gx && c.GridY is int gy)
            {
                sumX += gx;
                sumY += gy;
                n++;
            }
        }

        if (n == 0) return null;
        var cx = (float)((sumX / (double)n + 0.5) * _data.CellWorldSize);
        var cy = (float)((sumY / (double)n + 0.5) * _data.CellWorldSize);
        return (ws.FormId, cx, cy, ws.EditorId ?? $"0x{ws.FormId:X8}");
    }

    /// <summary>
    ///     Profiler hook: index of the exterior worldspace whose EditorID is <paramref name="name" />,
    ///     in the same index space <see cref="Profiler_GetWorldspaceCenter" /> uses. Null when no
    ///     worldspace matches.
    ///     <para>
    ///         The top-down capture path targets a worldspace by INDEX, which is unusable for a game
    ///         that ships hundreds of them (Starfield's main master alone has 433) — an index is
    ///         load-order-dependent and silently captures the wrong world when it shifts. This lets the
    ///         harness resolve the same name the lit-frame path already accepts.
    ///     </para>
    /// </summary>
    internal int? Profiler_TryFindWorldspaceIndexByName(string name)
    {
        if (_data is null || string.IsNullOrWhiteSpace(name)) return null;
        for (var i = 0; i < _data.Worldspaces.Count; i++)
        {
            if (string.Equals(_data.Worldspaces[i].EditorId, name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return null;
    }

    /// <summary>
    ///     Profiler hook: every scene in the loaded source that can be captured top-down — each
    ///     exterior worldspace, the unlinked-exterior set, and each interior cell — with the world
    ///     rectangle that frames it. Feeds the batch capture harness so a corpus run enumerates
    ///     subjects from the loaded data instead of being handed a list.
    ///     <para>
    ///         Subjects with nothing to draw are omitted: an exterior needs at least one cell with
    ///         grid coordinates, an interior at least one placed object (its extent is DERIVED from
    ///         those positions — interiors have no grid). Memory dumps routinely hold cell records
    ///         whose placements were never captured, and rendering those produces an empty PNG that
    ///         reads as a rendering failure rather than as absent data.
    ///     </para>
    ///     <para>
    ///         Ordering is exteriors (largest cell count first, so the big worldspaces are captured
    ///         while the process is youngest) then interiors by name, for stable, resumable runs.
    ///     </para>
    /// </summary>
    internal IReadOnlyList<TopDownCaptureSubject> Profiler_EnumerateTopDownSubjects()
    {
        if (_data is null) return [];

        var cellSize = _data.CellWorldSize;
        var exteriors = new List<TopDownCaptureSubject>();
        var interiors = new List<TopDownCaptureSubject>();

        foreach (var ws in _data.Worldspaces)
        {
            if (TryFrameCellGrid(ws.Cells, cellSize, TopDownSubjectKind.Worldspace, ws.FormId,
                    ws.EditorId ?? ws.FullName ?? $"0x{ws.FormId:X8}") is { } subject)
            {
                exteriors.Add(subject);
            }
        }

        if (TryFrameCellGrid(_data.UnlinkedExteriorCells, cellSize, TopDownSubjectKind.UnlinkedExterior,
                0u, "UnlinkedExterior") is { } unlinked)
        {
            exteriors.Add(unlinked);
        }

        foreach (var cell in _data.InteriorCells)
        {
            if (TryFrameInterior(cell) is { } subject)
            {
                interiors.Add(subject);
            }
        }

        exteriors.Sort((a, b) => b.CellCount.CompareTo(a.CellCount));
        interiors.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        exteriors.AddRange(interiors);
        return exteriors;
    }

    /// <summary>
    ///     Frames a set of exterior cells by their grid coordinates. The rectangle spans whole cells
    ///     (max edge is the far side of the last cell, hence the +1) so nothing on a boundary cell is
    ///     clipped. Null when no cell carries grid coordinates.
    /// </summary>
    private static TopDownCaptureSubject? TryFrameCellGrid(
        IEnumerable<CellRecord> cells, float cellSize, TopDownSubjectKind kind, uint formId, string name)
    {
        var gxs = new List<float>();
        var gys = new List<float>();
        var zs = new List<float>();
        var count = 0;
        var placements = 0;
        var nonPersistent = 0;
        var terrainCells = 0;
        foreach (var c in cells)
        {
            if (c.GridX is not int gx || c.GridY is not int gy) continue;
            placements += c.PlacedObjects.Count;

            // Residency test (USER RULING): only cells the capture actually RETAINED shape the
            // subject. Persistent refs (doors, activators) exist for every cell in the file
            // whether or not it was ever resident — WastelandNV's persistent activators alone
            // stretched every frame to most of the worldspace while only small portions were
            // captured. Non-persistent refs and terrain exist only where the cell was resident.
            var cellNonPersistent = 0;
            foreach (var p in c.PlacedObjects)
            {
                if (!p.IsPersistent) cellNonPersistent++;
            }

            // Authored terrain only: CreateLandscape's flat plane is the engine's (LandHeightmap.IsEngineDefault), so
            // it neither shapes a subject's frame nor counts toward its cells.
            var hasTerrain = c.Heightmap is { IsEngineDefault: false } || c.RuntimeTerrainMesh is not null;
            if (hasTerrain) terrainCells++;
            nonPersistent += cellNonPersistent;
            if (cellNonPersistent == 0 && !hasTerrain) continue;

            count++;

            // One grid sample per CAPTURED ref (terrain-only cells anchor themselves once):
            // the percentile below then frames where the capture's mass actually is, instead of
            // letting a couple of stray far-flung resident cells stretch the frame across the
            // worldspace the way min/max did.
            var weight = Math.Max(cellNonPersistent, 1);
            for (var w = 0; w < weight; w++)
            {
                gxs.Add(gx);
                gys.Add(gy);
            }

            foreach (var p in c.PlacedObjects)
            {
                if (float.IsFinite(p.Z)) zs.Add(p.Z);
            }
        }

        if (count == 0) return null;

        // Percentile bands on the ref-weighted grid samples AND on Z, for the same reason as the
        // interior framer: dump captures carry stray resident cells and orphan placements far
        // from the capture's mass, and min/max framing hands the whole worldspace to them. The
        // auto-fit pass grows the frame back if genuinely-drawn content ends up clipped.
        var (minGxF, maxGxF) = PercentileRange(gxs);
        var (minGyF, maxGyF) = PercentileRange(gys);
        var minGx = (int)MathF.Floor(minGxF);
        var maxGx = (int)MathF.Ceiling(maxGxF);
        var minGy = (int)MathF.Floor(minGyF);
        var maxGy = (int)MathF.Ceiling(maxGyF);
        var (minZ, maxZ) = zs.Count > 0 ? PercentileRange(zs) : (0f, 0f);

        return new TopDownCaptureSubject(
            kind, formId, name,
            minGx * cellSize, (maxGx + 1) * cellSize,
            minGy * cellSize, (maxGy + 1) * cellSize,
            minZ, maxZ,
            count, placements,
            // Exterior water is worldspace-level (WRLD NAM2 default, per-cell XCLW override), not
            // something an individual cell has to opt into, so it always participates outdoors.
            HasWater: true,
            NonPersistentCount: nonPersistent,
            TerrainCellCount: terrainCells);
    }

    /// <summary>
    ///     Frames an interior from the spread of its placed objects, padded by
    ///     <see cref="InteriorFrameMarginFraction" /> so wall geometry whose ORIGIN sits at the
    ///     bounding edge still has its mesh inside the picture. Falls back to a minimum span for
    ///     interiors whose objects are nearly coincident, which would otherwise frame a
    ///     degenerate (zero-width) rectangle the ortho projection cannot build. Null when the
    ///     cell has no positioned objects.
    /// </summary>
    private static TopDownCaptureSubject? TryFrameInterior(CellRecord cell)
    {
        // Percentile box, not min/max. Dump-recovered interiors carry orphan refs attributed to the
        // cell whose coordinates are nowhere near it (HooverDamIntPowerPlant04 holds hundreds of
        // Utl* orphans; see the xex21 attribution work) — one such placement stretches a min/max
        // box to tens of thousands of units, and at the fixed capture scale that demanded a ~5 GB
        // render target and failed the whole subject with E_OUTOFMEMORY. Trimming the coordinate
        // tails frames the room the refs actually describe; the auto-fit pass then recovers any
        // real geometry the trim grazed.
        var xs = new List<float>(cell.PlacedObjects.Count);
        var ys = new List<float>(cell.PlacedObjects.Count);
        var zs = new List<float>(cell.PlacedObjects.Count);
        var nonPersistent = 0;
        foreach (var p in cell.PlacedObjects)
        {
            if (!float.IsFinite(p.X) || !float.IsFinite(p.Y) || !float.IsFinite(p.Z)) continue;
            xs.Add(p.X);
            ys.Add(p.Y);
            zs.Add(p.Z);
            if (!p.IsPersistent) nonPersistent++;
        }

        var count = xs.Count;
        if (count == 0) return null;

        var (minX, maxX) = PercentileRange(xs);
        var (minY, maxY) = PercentileRange(ys);
        var (minZ, maxZ) = PercentileRange(zs);

        var span = MathF.Max(maxX - minX, maxY - minY);
        var margin = MathF.Max(span * InteriorFrameMarginFraction, MinInteriorFrameMargin);
        minX -= margin;
        maxX += margin;
        minY -= margin;
        maxY += margin;

        return new TopDownCaptureSubject(
            TopDownSubjectKind.Interior, cell.FormId,
            cell.EditorId ?? cell.FullName ?? $"0x{cell.FormId:X8}",
            minX, maxX, minY, maxY, minZ, maxZ, 1, count,
            // The flag WorldSpatialIndex.BuildInterior gives the quad by, so the showWater switch and the quad
            // cannot disagree.
            HasWater: cell.HasWater,
            NonPersistentCount: nonPersistent);
    }

    /// <summary>
    ///     The [2nd, 98th] percentile range of <paramref name="values" /> — the coordinate band the
    ///     bulk of a cell's placements actually occupy. Small sets keep plain min/max: with a handful
    ///     of refs every one of them is load-bearing and nothing can be called an outlier.
    /// </summary>
    private static (float Min, float Max) PercentileRange(List<float> values)
    {
        values.Sort();
        if (values.Count < 20) return (values[0], values[^1]);

        var lo = (int)(values.Count * 0.02f);
        var hi = values.Count - 1 - lo;
        return (values[lo], values[hi]);
    }

    internal void Profiler_SetCameraPose(RendererProfilerCameraPose pose)
    {
        _camera.Position = pose.Position;
        _camera.Yaw = pose.Yaw;
        _camera.Pitch = Math.Clamp(
            pose.Pitch,
            -MathF.PI * 0.5f + 0.01f,
            MathF.PI * 0.5f - 0.01f);
        // Camera automation often reuses the effective pose after a reduction. That is not a
        // new distance request and must not erase the original requested coverage in telemetry.
        if (!_memoryDistanceAdaptationEnabled || !pose.RenderDistance.Equals(_renderDistance))
        {
            SetRenderDistance(pose.RenderDistance);
        }
    }

    /// <summary>
    ///     Profiler-only pose setter for an explicitly bounded one-shot capture. It deliberately
    ///     bypasses <see cref="SetRenderDistance" /> so a local evidence frame may use less than the
    ///     live UI's four-cell floor; it does not synchronize the settings slider or change the
    ///     interactive funnel. Callers must label the excluded outside-radius content in telemetry
    ///     and still wait for a clean fixpoint inside this radius.
    /// </summary>
    internal void Profiler_SetCaptureCameraPose(RendererProfilerCameraPose pose)
    {
        if (!float.IsFinite(pose.RenderDistance) || pose.RenderDistance <= 0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pose),
                pose.RenderDistance,
                "Capture render distance must be finite and positive.");
        }

        _camera.Position = pose.Position;
        _camera.Yaw = pose.Yaw;
        _camera.Pitch = Math.Clamp(
            pose.Pitch,
            -MathF.PI * 0.5f + 0.01f,
            MathF.PI * 0.5f - 0.01f);
        _memoryDistanceAdaptationEnabled = false;
        _renderDistance = pose.RenderDistance;
        _camera.FarPlane = _renderDistance * 2f + MathF.Abs(_camera.Position.Z) + 2f * _cellSize;
    }

    /// <summary>
    ///     Profiler hook: apply <c>--capture-fov</c>. Clamped to the same [30,110]° range the live
    ///     FOV slider enforces so a replayed pose can never exceed what the viewer itself allows.
    /// </summary>
    internal void Profiler_SetCameraFov(float degrees)
    {
        var clamped = Math.Clamp(degrees, MinFovDegrees, MaxFovDegrees);
        _camera.FovYRadians = clamped * (MathF.PI / 180f);
    }

    internal void Profiler_ClearInputState()
    {
        _controller.ClearKeys();
        _toggleKeysDown.Clear();
        _mouseDragActive = false;
    }

    // Live back-buffer readback (BethesdaRendererProfiler --profile-end-backbuffer) ----------------------------

    /// <summary>
    ///     Profiler hook: reads back the swap chain's back buffer of the NEXT live frame this control presents. That
    ///     frame records the copy in place of its final RENDER_TARGET to PRESENT transition, after the tonemap and every
    ///     LDR overlay, so the bytes are the presented image; a worker waits for the frame's fence. Ordinary frames see
    ///     a null request and record exactly what they always did. UI thread only; one request at a time. With a pinned
    ///     clock the frame read back is the second one: the first primes the sun shadows at the pinned time
    ///     (<see cref="ProfilerBackBufferClock" />).
    /// </summary>
    internal Task<GpuBackBufferReadbackResult> Profiler_ReadBackNextPresentedFrameAsync(
        float? pinnedAnimationSeconds = null)
    {
        if (_profilerBackBufferReadback is not null)
        {
            throw new InvalidOperationException("A back-buffer readback is already pending.");
        }

        var request = new GpuBackBufferReadback12();
        if (pinnedAnimationSeconds is { } pinned)
        {
            _profilerBackBufferClock.Arm(request, pinned);
        }

        _renderRetirement.RetainReadback(request.Completion, request);
        _profilerBackBufferReadback = request;
        return request.Completion;
    }

    /// <summary>
    ///     Profiler hook: cancels a pending back-buffer readback no frame has recorded yet (for example when the view
    ///     stopped presenting). False when there is none or a frame already owns its GPU work.
    /// </summary>
    internal bool Profiler_CancelBackBufferReadback()
    {
        if (_profilerBackBufferReadback is not { } request || !request.TryCancel())
        {
            return false;
        }

        _profilerBackBufferReadback = null;
        return true;
    }

    /// <summary>
    ///     Records the armed readback's copy into the open live frame. True when the copy, with the back buffer's
    ///     transition to PRESENT, was recorded; false when the readback could not be allocated, in which case the
    ///     request has faulted and the caller finishes the back buffer as usual.
    /// </summary>
    private bool TryRecordProfilerBackBufferCopy(
        GpuBackBufferReadback12 request,
        GpuCommandRecorder12 recorder,
        Vortice.Direct3D12.ID3D12Resource backBuffer,
        GpuSwapChainSurface12 surface,
        long frameNumber)
    {
        // Facts that explain a live frame's bytes. Unless the profiler pinned the animation clock, the live clocks run,
        // so two runs agree byte for byte only where nothing on screen animates; these say how far the clocks had run.
        // Eye adaptation is never pinned: it keeps the live history, as a pinned capture does.
        var annotations = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["backBufferFormat"] = GpuSwapChainSurface12.BackBufferFormat.ToString(),
            ["sampleCount"] = surface.SampleCount,
            ["projectionMode"] = _projectionMode.ToString(),
            ["requestedRenderDistanceCells"] = _fullDetailMemoryPolicy.RequestedCells,
            ["effectiveRenderDistanceCells"] = _renderDistance / _cellSize,
            ["adaptiveRenderDistance"] = _memoryDistanceAdaptationEnabled,
            ["liveDeltaSeconds"] = FiniteOrNull(_lastDeltaSeconds),
            ["liveWindClockSeconds"] = FiniteOrNull(_windClockSeconds),
            ["pinnedAnimationSeconds"] = _profilerBackBufferClock.PinnedSeconds,
            ["liveWaterAnimationSeconds"] = _showWater && _water is not null
                ? FiniteOrNull(_water.LastStats.WaterAnimationSeconds)
                : null
        };
        if (request.TryRecordCopy(
                recorder,
                _gpu12!.Device,
                _gpu12.FrameFence,
                backBuffer,
                surface.Width,
                surface.Height,
                frameNumber,
                annotations))
        {
            return true;
        }

        _profilerBackBufferReadback = null;
        return false;

        static float? FiniteOrNull(float value) => float.IsFinite(value) ? value : null;
    }

    /// <summary>Hands a recorded readback to its worker once the frame that carries it has been submitted.</summary>
    private void SubmitProfilerBackBufferReadback(GpuBackBufferReadback12 request, ulong fenceValue)
    {
        // Only the active slot is cleared. The retirement owner retains this exact request through worker
        // completion and successful native release, including cleanup-only retries after a faulted Completion.
        _profilerBackBufferReadback = null;
        request.Submit(fenceValue);
    }

    /// <summary>
    ///     Fails a readback whose live frame threw after recording its copy (the frame was abandoned, so its worker
    ///     would never start). A request no frame has recorded yet stays armed for the next frame.
    /// </summary>
    private void AbandonProfilerBackBufferReadback(Exception reason)
    {
        if (_profilerBackBufferReadback is { IsRecorded: true } request)
        {
            _profilerBackBufferReadback = null;
            request.Abandon(reason);
        }
    }

    // Inherited-state trace (FALLOUT_VIEWER_INHERITED_STATE_TRACE, BethesdaRendererProfiler --trace-inherited-state) --

    /// <summary>
    ///     Reads the state a render body inherits from the body before it (R1 instrument C0.3c): the reference and
    ///     water renderers' per-call state, the b3 sun-shadow constants last bound, the control's atmosphere gates and
    ///     the persistent SRV slots. Reads only; no renderer state, command list or GPU resource is touched.
    /// </summary>
    private InheritedStateSnapshot ReadInheritedState()
    {
        var references = _references;
        var water = _water;
        var shadow = _lastBoundShadowConstants;
        return new InheritedStateSnapshot(
            HasReferences: references is not null,
            LeafBillboardRight: references?.LeafBillboardRight ?? default,
            LeafBillboardUp: references?.LeafBillboardUp ?? default,
            Visibility: references?.VisibilityKey ?? default,
            TransparencyStreamActive: references?.TransparencyStreamActive ?? false,
            ShadowCaptureArmed: references?.ShadowCaptureArmed ?? false,
            CaptureWindActive: references?.CaptureWindActive ?? false,
            AnimationClockSeconds: references?.AnimationClockSeconds ?? 0d,
            ReferenceSceneDepthIndex: references?.DeferredSceneDepthIndex ?? InheritedStateTrace.NoBindlessIndex,
            ReferenceSceneDepthSampleCount: references?.DeferredSceneDepthSampleCount ?? 0,
            ShadowParams0: shadow.Params0,
            ShadowParams1: shadow.Params1,
            ShadowParams2: shadow.Params2,
            ShadowParams3: shadow.Params3,
            ShadowMatricesHash: InheritedStateTrace.HashMatrices(
                shadow.Matrix0, shadow.Matrix1, shadow.Matrix2, shadow.Matrix3),
            HasWater: water is not null,
            WaterSceneDepthIndex: water?.SceneDepthIndex ?? InheritedStateTrace.NoBindlessIndex,
            WaterSceneDepthSampleCount: water?.SceneDepthSampleCount ?? 0,
            WaterReflectionIndex: water?.ReflectionIndex ?? InheritedStateTrace.NoBindlessIndex,
            WaterReflectionSceneWidth: water?.ReflectionSceneWidth ?? 0u,
            WaterReflectionSceneHeight: water?.ReflectionSceneHeight ?? 0u,
            WaterReflectionIsScene: water?.ReflectionIsScene ?? false,
            ShowLighting: _showLighting,
            ShowFog: _showFog,
            ShowSky: _showSky,
            DepthSrvIndex: _depthSrv?.BindlessIndex,
            CaptureDepthSrvIndex: _captureDepthSrv?.BindlessIndex,
            CaptureWaterOpaqueSnapshotSrvIndex: _captureWaterOpaqueSnapshotSrv?.BindlessIndex,
            OpaqueDepthSnapshotSrvIndex: _opaqueDepthSnapshotSrv?.BindlessIndex,
            WaterOpaqueSnapshotSrvIndex: _waterOpaqueSnapshotSrv?.BindlessIndex,
            WaterReflectionSrvIndex: _waterReflectionSrv?.BindlessIndex);
    }

    /// <summary>
    ///     Writes one inherited-state event for a capture, top-down or export pass. Call sites guard on
    ///     <see cref="InheritedStateTrace.IsEnabled" />, so with the trace off none of this runs.
    /// </summary>
    /// <param name="pass">The render body.</param>
    /// <param name="phase">Entry (what it inherits) or exit (what it leaves behind).</param>
    /// <param name="passFields">Extra facts of this pass, appended to the event; may be null.</param>
    private void TraceInheritedState(
        InheritedStateTracePass pass,
        InheritedStateTracePhase phase,
        IReadOnlyDictionary<string, object?>? passFields = null)
    {
        if (_inheritedStateTraceFailed || !RendererProfilerTrace.IsEnabled)
        {
            return;
        }

        try
        {
            var fields = InheritedStateTrace.ToFields(pass, phase, _profileFrameIndex, ReadInheritedState());
            if (passFields is not null)
            {
                foreach (var (key, value) in passFields)
                {
                    fields[key] = value;
                }
            }

            RendererProfilerTrace.Event(InheritedStateTrace.EventName, fields);
        }
        catch (Exception ex)
        {
            DisableInheritedStateTrace(ex);
        }
    }

    /// <summary>Holds the live frame's entry snapshot until <see cref="TraceLiveInheritedStateOnExit" />.</summary>
    private void TraceLiveInheritedStateOnEnter()
    {
        if (_inheritedStateTraceFailed || !RendererProfilerTrace.IsEnabled)
        {
            return;
        }

        try
        {
            _liveInheritedStateOnEnter = ReadInheritedState();
        }
        catch (Exception ex)
        {
            DisableInheritedStateTrace(ex);
        }
    }

    /// <summary>
    ///     Writes the live frame's entry and exit snapshots, but only when either differs from the last traced live
    ///     frame: a settled view writes nothing, and every change is written with the frame it first appears in.
    /// </summary>
    private void TraceLiveInheritedStateOnExit(long frameNumber)
    {
        if (_inheritedStateTraceFailed || !RendererProfilerTrace.IsEnabled)
        {
            return;
        }

        try
        {
            var enter = _liveInheritedStateOnEnter;
            var exit = ReadInheritedState();
            if (_lastTracedLiveInheritedState is { } last && last.Enter == enter && last.Exit == exit)
            {
                return;
            }

            _lastTracedLiveInheritedState = (enter, exit);
            RendererProfilerTrace.Event(
                InheritedStateTrace.EventName,
                InheritedStateTrace.ToFields(
                    InheritedStateTracePass.Live, InheritedStateTracePhase.Enter, frameNumber, enter));
            RendererProfilerTrace.Event(
                InheritedStateTrace.EventName,
                InheritedStateTrace.ToFields(
                    InheritedStateTracePass.Live, InheritedStateTracePhase.Exit, frameNumber, exit));
        }
        catch (Exception ex)
        {
            DisableInheritedStateTrace(ex);
        }
    }

    /// <summary>
    ///     Silences the inherited-state trace after a failed read or write (a full disk, a closed trace), so tracing
    ///     can never change what a render body does.
    /// </summary>
    private void DisableInheritedStateTrace(Exception ex)
    {
        _inheritedStateTraceFailed = true;
        Log.Warn("WorldView3DControl: inherited-state trace disabled after a failure: {0}", ex.Message);
    }


    private static double ParseNonNegativeDouble(string? value, double fallback)
    {
        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) &&
               parsed >= 0
            ? parsed
            : fallback;
    }

    private static bool ShouldUpdateLayoutValue(double current, double next)
    {
        if (double.IsNaN(current) || double.IsInfinity(current))
        {
            return true;
        }

        return Math.Abs(current - next) >= 0.5d;
    }

    private long StartProfileTimestamp() => _profileLogging ? Stopwatch.GetTimestamp() : 0;

    private static double ElapsedMilliseconds(long started) =>
        started == 0 ? 0 : Stopwatch.GetElapsedTime(started).TotalMilliseconds;
}
