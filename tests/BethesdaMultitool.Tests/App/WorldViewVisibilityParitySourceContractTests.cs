using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the live-view parent visibility contract at the profiler-capture and HUD seams. Renderer
///     stats are retained between draws, so a disabled layer must gate both submission and every
///     diagnostic consumer; otherwise hidden geometry can appear in the PNG while telemetry reports
///     it disabled, or the HUD can present the last enabled frame as current.
/// </summary>
public sealed class WorldViewVisibilityParitySourceContractTests
{
    [Fact]
    public void CaptureUsesOneParentDecisionForOpaqueDepthAndDeferredPasses()
    {
        var source = SourceContract.ReadAppSource("WorldView3DControl.SceneCapture.cs");
        var core = SourceContract.Extract(
            source,
            "private async Task<byte[]?> CaptureSceneCoreAsync",
            "private RendererProfilerScenarioSnapshot BuildProfilerScenarioSnapshot");
        var compact = Compact(core);

        // R1 C1: the capture reads the parent layer toggles from CaptureFrameInputs, which it fills once
        // from the same live fields.
        Assert.Contains(
            "varcaptureTerrainEnabled=captureInputs.ShowTerrain&&_terrainisnotnull;",
            compact,
            StringComparison.Ordinal);
        Assert.Contains(
            "varcaptureReferencesEnabled=captureInputs.ShowReferences&&_referencesisnotnull;",
            compact,
            StringComparison.Ordinal);
        Assert.Contains(
            "varcaptureWaterEnabled=captureInputs.ShowWater&&_waterisnotnull;",
            compact,
            StringComparison.Ordinal);
        var inputs = Compact(SourceContract.Extract(
            source,
            "private CaptureFrameInputs ReadCaptureFrameInputs()",
            "private async Task<byte[]?> CaptureSceneCoreAsync"));
        Assert.Contains("ShowTerrain:_showTerrain,", inputs, StringComparison.Ordinal);
        Assert.Contains("ShowReferences:_showReferences,", inputs, StringComparison.Ordinal);
        Assert.Contains("ShowWater:_showWater,", inputs, StringComparison.Ordinal);

        Assert.Contains(
            "varcaptureDepthAvailable=(captureReferencesEnabled||captureWaterEnabled)&&",
            compact,
            StringComparison.Ordinal);
        Assert.Contains(
            "varcaptureReferencesUseDepth=captureReferencesEnabled&&captureDepthAvailable;",
            compact,
            StringComparison.Ordinal);
        Assert.Contains(
            "varcaptureWaterUsesDepth=captureWaterEnabled&&captureDepthAvailable;",
            compact,
            StringComparison.Ordinal);

        // FO76-CLIPMAP-DRAW design 4.1 (R2-30): the Fallout 76 ground grids ride inside the same parent decision and
        // stand in for the near terrain when the capture draws them, cut with the capture's own camera, aspect and far
        // plane; their own gate (TerrainClipmapViewPolicy.CaptureDrawsClipmap, tested headless) needs the Terrain
        // parent too.
        SourceContract.AssertOrder(
            compact,
            "if(captureTerrainEnabled){if(captureClipmapDrawn){" +
            "_terrainClipmap!.RenderCapture(viewProj,captureRenderOrigin,_camera,aspect,_camera.FarPlane",
            "}else{_terrain!.Render(viewProj,cylinder,captureRenderOrigin);}}");
        Assert.Contains(
            "varcaptureClipmapDrawn=Core.WorldData.TerrainClipmap.TerrainClipmapViewPolicy.CaptureDrawsClipmap(" +
            "captureInputs.ShowTerrain,_terrainClipmap?.IsLoaded==true,_terrainClipmapLiveFrameDrawn);",
            compact,
            StringComparison.Ordinal);
        Assert.Contains(
            "if(captureReferencesEnabled){_references!.Render(",
            compact,
            StringComparison.Ordinal);
        Assert.DoesNotContain("_terrain?.Render(viewProj,cylinder);", compact, StringComparison.Ordinal);
        Assert.DoesNotContain("_references?.Render(", compact, StringComparison.Ordinal);

        var streamDecision = SourceContract.Extract(
            core,
            "var captureStreamTransparency",
            "_references?.SetTransparencyStreamActive");
        Assert.Contains("captureWaterEnabled && captureReferencesEnabled", streamDecision, StringComparison.Ordinal);
        Assert.Contains(
            "if(captureReferencesEnabled&&_water!.HasVisibleWaterToPartition(cylinder))",
            compact,
            StringComparison.Ordinal);
        Assert.Contains(
            "if(captureReferencesEnabled){if(captureWaterTransparencyPartitioned){" +
            "_references!.RenderBlendedDeferredAtOrAboveWater",
            compact,
            StringComparison.Ordinal);

        // Water is a sibling, not a child, of Meshes. Already-discovered placed-NIF planes stay in
        // the Water pass when reference geometry is hidden, exactly as in the live frame.
        Assert.Contains(
            "if(captureWaterEnabled&&_referencesisnotnull){" +
            "_water!.SetNifWaterPlanes(_references.NifWaterPlanes);}",
            compact,
            StringComparison.Ordinal);
    }

    [Fact]
    public void CaptureSettleAndTelemetryTreatDisabledStatsAsUnavailable()
    {
        var source = SourceContract.ReadAppSource("WorldView3DControl.SceneCapture.cs");
        var hooks = SourceContract.Extract(
            source,
            "internal bool Profiler_IsReferenceStreamingQuiesced",
            "internal void Profiler_SetGameDay");
        var hooksCompact = Compact(hooks);

        // FO76-CLIPMAP-DRAW addendum B9.1, B9.2: in both gates the near terrain's stats go through NearGateStats (null
        // once the last live frame drew the Fallout 76 ground grids, whose frames never run the near renderer) and the
        // grids' stats through GateStats, taken for the capture's camera (both tested headless).
        Assert.Contains(
            "StreamingQuiescence.IsQuiesced(" +
            "_showReferences?_references?.LastStats:null," +
            "terrain:Core.WorldData.TerrainClipmap.TerrainClipmapViewPolicy.NearGateStats(" +
            "_showTerrain,_terrainClipmapLiveFrameDrawn,_terrain?.LastStats),strict:true," +
            "terrainClipmap:Core.WorldData.TerrainClipmap.TerrainClipmapViewPolicy.GateStats(" +
            "_showTerrain,_terrainClipmapLiveFrameDrawn," +
            "_terrainClipmap?.StatsFor(newVector2(_camera.Position.X,_camera.Position.Y))));",
            hooksCompact,
            StringComparison.Ordinal);
        Assert.Contains(
            "CaptureSceneCensus.From(" +
            "_showReferences?_references?.LastStats:null," +
            "Core.WorldData.TerrainClipmap.TerrainClipmapViewPolicy.NearGateStats(" +
            "_showTerrain,_terrainClipmapLiveFrameDrawn,_terrain?.LastStats)," +
            "Core.WorldData.TerrainClipmap.TerrainClipmapViewPolicy.GateStats(" +
            "_showTerrain,_terrainClipmapLiveFrameDrawn," +
            "_terrainClipmap?.StatsFor(newVector2(_camera.Position.X,_camera.Position.Y))));",
            hooksCompact,
            StringComparison.Ordinal);

        var core = SourceContract.Extract(
            source,
            "private async Task<byte[]?> CaptureSceneCoreAsync",
            "private RendererProfilerScenarioSnapshot BuildProfilerScenarioSnapshot");
        var coreCompact = Compact(core);
        Assert.Contains(
            "varcaptureReferenceStats=captureReferencesEnabled?_references!.LastStats:null;",
            coreCompact,
            StringComparison.Ordinal);
        Assert.Contains(
            "varcaptureWaterStats=captureWaterEnabled?_water!.LastStats:null;",
            coreCompact,
            StringComparison.Ordinal);
        // Review K25-5: a capture that draws the grids reports the grids' stats, never the near terrain's. Near miss:
        // the near stats reported in a grids capture (draws the capture never made).
        SourceContract.AssertOrder(
            coreCompact,
            "varcaptureGroundStats=captureClipmapDrawn?_terrainClipmap!.LastStats:_terrain?.LastStats;",
            "varcaptureTerrainStats=captureTerrainEnabled?captureGroundStats:null;");
        Assert.DoesNotContain("captureTerrainEnabled?_terrain!.LastStats", coreCompact, StringComparison.Ordinal);

        var telemetry = SourceContract.Extract(
            source,
            "private void EmitCaptureParityTelemetry",
            "RendererProfilerTrace.Event(\"capture-state\"");
        var telemetryCompact = Compact(telemetry);
        Assert.Contains(
            "if(referenceStatsisnull||_referencesisnull){" +
            "fields[\"belowWaterBlendPartition\"]=null;}",
            telemetryCompact,
            StringComparison.Ordinal);
        Assert.Contains(
            "fields[\"animationClockPinned\"]=animationTimeSecondsisnotnull;" +
            "fields[\"animationClockSeconds\"]=animationTimeSeconds;",
            telemetryCompact,
            StringComparison.Ordinal);
        Assert.DoesNotContain("varterrainStats=_showTerrain", telemetryCompact, StringComparison.Ordinal);
    }

    [Fact]
    public void HudGatesRetainedLayerCountersButAlwaysReportsPipelineFailure()
    {
        var source = SourceContract.ReadAppSource("WorldView3DControl.Hud.cs");
        var update = SourceContract.Extract(source, "private void UpdateHud", "private float NormalizedYawDegrees");
        var compact = Compact(update);

        Assert.Contains(
            "varbelowWaterBlendedDraws=_showReferences?" +
            "_references?.LastBelowWaterBlendedDraws??0:0;",
            compact,
            StringComparison.Ordinal);
        Assert.Contains(
            "varpartitionedBlendedCandidates=_showReferences?" +
            "_references?.LastPartitionedBlendedCandidates??0:0;",
            compact,
            StringComparison.Ordinal);
        Assert.Contains(
            "vartruncatedDraws=_showReferences?_references?.LastFrameDrawsTruncated??0:0;",
            compact,
            StringComparison.Ordinal);
        Assert.Contains(
            "if(_showFrameStats&&_showTerrain&&_terrainisnotnull)",
            compact,
            StringComparison.Ordinal);
        Assert.Contains(
            "if(_showFrameStats&&_showReferences&&_referencesisnotnull)",
            compact,
            StringComparison.Ordinal);
        // FO76-CLIPMAP-DRAW design 6.2: the ground grids' line shows their counters only while the last live frame drew
        // them (a projection frame or hidden terrain leaves them retained, not current).
        Assert.Contains(
            "if(_terrainClipmapLiveFrameDrawn&&_terrainClipmapis{IsLoaded:true}terrainClipmap)",
            compact,
            StringComparison.Ordinal);

        // This is availability, not a retained per-frame counter: hiding Meshes must not conceal a
        // real renderer initialization failure that explains why the layer cannot be re-enabled.
        Assert.Contains(
            "if(_referencePipelineInitErroris{Length:>0}referenceError)",
            compact,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     FO76-CLIPMAP-DRAW design 4.1 and 9.2 (addendum B6, B10; part C R2): the Fallout 76 ground grids'
    ///     construction guard and width, debug toggles, cell-grid hooks, teardown order, applied Ground detail, live
    ///     frame order and capture far plane. D3D12 ordering and lifetime wiring in the Windows-only partials, which no
    ///     headless test can run (the grids' gates are TerrainClipmapViewPolicy's, tested headless, and their passes
    ///     TerrainClipmapRenderer12's, pinned by its own contract test). Near misses: the grids built for every game,
    ///     or at the game's width after a rebuild while the ground policy holds a wider one; a debug toggle that leaves
    ///     the grids behind; the grids loaded before the near terrain's grid, or left loaded in an interior; the grids
    ///     disposed after the near terrain whose texture resolver they borrow; the row's width sent to the grids past
    ///     the ground policy (its memory step bypassed), or only for a game the View rows apply to; Update after the
    ///     far plane or the projection (a stale reach), or the live pass cut before the far plane it cuts with; the
    ///     near terrain drawn in a frame that draws the grids; the grids drawn outside the terrain timestamp region;
    ///     the capture far plane not overridden (the far ground clipped) or taken from the live camera's reach; a
    ///     capture that refills the grids or recuts the live pass's list.
    /// </summary>
    [Fact]
    public void Fallout76GroundGridsAreBuiltForFallout76AloneAndWiredInFrameAndTeardownOrder()
    {
        var assets = SourceContract.ReadAppSource("WorldView3DControl.Assets.cs");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(assets, "private void RebuildAssetPipelines()", "TryInitReferencePipeline("),
            "_terrain = terrain12;",
            "if (_data.Game == BethesdaMultitool.Core.Games.BethesdaGame.Fallout76 &&" +
            " _terrain is not null && _textureResolver12 is not null)",
            "var terrainClipmap12 = new BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.TerrainClipmapRenderer12(",
            "level0Width: Core.WorldData.TerrainClipmap.TerrainClipmapMemoryPlan.Level0WidthFromCells(" +
            "_groundDetailMemoryPolicy.EffectiveCells));",
            "terrainClipmap12.SetDebugModes(_showTerrainTextures, _showVertexColors);",
            "_terrainClipmap = terrainClipmap12;");
        Assert.Equal(1, SourceContract.CountOccurrences(assets, "D3D12.TerrainClipmapRenderer12("));
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(assets, "private void RetireAssetPipelines()", "private void RebuildAssetPipelines()"),
            "_commandRecorder12?.WaitForGpuIdle();",
            "_terrainClipmap?.Dispose();",
            "_terrainClipmap = null;",
            "_terrainClipmapLiveFrameDrawn = false;",
            "_terrain?.Dispose();",
            "_textureResolver12?.Dispose();");

        var toolbar = SourceContract.ReadAppSource("WorldView3DControl.Toolbar.cs");
        Assert.Equal(2, SourceContract.CountOccurrences(toolbar,
            "_terrainClipmap?.SetDebugModes(_showTerrainTextures, _showVertexColors);"));

        var lifecycle = SourceContract.ReadAppSource("WorldView3DControl.Lifecycle.cs");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(lifecycle, "private void DisposeRenderResources()", "DisposeD3D12Backend();"),
            "_commandRecorder12?.WaitForGpuIdle();",
            "_terrainClipmap?.Dispose();",
            "_terrainClipmap = null;",
            "_terrainClipmapLiveFrameDrawn = false;",
            "_terrain?.Dispose();",
            "_textureResolver12?.Dispose();");

        var cells = SourceContract.ReadAppSource("WorldView3DControl.Cells.cs");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(cells, "private void TryBuildCellGrid()", "private void LoadDistantTerrain("),
            "BuildInteriorCellGrid(interior);",
            "return;",
            "_terrain?.LoadData(_cellGridLookup, _spatialIndex, _data.RenderCache);",
            "LoadDistantTerrain(_data, activeWorldspace?.EditorId);");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(cells, "private void BuildInteriorCellGrid(CellRecord interior)", "_water?.SetGame("),
            "_terrain?.LoadData(_cellGridLookup, _spatialIndex, _data.RenderCache);",
            "UnloadDistantTerrain();");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(cells, "private void LoadDistantTerrain(", "private void UnloadDistantTerrain()"),
            "if (_terrainClipmap is not { } terrainClipmap)",
            "terrainClipmap.LoadWorld(btdPath, index.Settings);",
            "return;",
            "terrainClipmap.Unload();");
        SourceContract.AssertContainsIgnoringWhitespace(
            "_terrainClipmap?.Unload();",
            SourceContract.Extract(cells, "private void UnloadDistantTerrain()", "_objectLodIndex = null;"));

        var pipeline = SourceContract.ReadAppSource("WorldView3DControl.Pipeline.cs");
        var apply = SourceContract.Extract(pipeline, "private void ApplyResolvedView(", "private void LogAppliedView(");
        SourceContract.AssertOrderIgnoringWhitespace(
            apply,
            "_appliedView = resolved;",
            "_groundDetailMemoryPolicy.Request(GroundDetail.Level0Width(resolved) / (float)GroundDetail.TexelsPerCell,",
            "_terrainClipmap?.SetLevel0Width(Core.WorldData.TerrainClipmap.TerrainClipmapMemoryPlan" +
            ".Level0WidthFromCells(_groundDetailMemoryPolicy.EffectiveCells));",
            "if (DetailDistances.For(resolved, _cellSize) is not { } distances)");
        Assert.DoesNotContain("RequestedCells", apply, StringComparison.Ordinal);
        // Review C-5: never the cells times 256 cast (exact only at 4 to 64 cells; SetLevel0Width throws otherwise).
        Assert.DoesNotContain("EffectiveCells *", apply + assets, StringComparison.Ordinal);

        var frame = SourceContract.ReadAppSource("WorldView3DControl.Frame.cs");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(
                frame,
                "var clipmapDrawn = Core.WorldData.TerrainClipmap.TerrainClipmapViewPolicy.LiveFrameDrawsClipmap(",
                "GpuTimestampRegion.TerrainEnd"),
            "_terrainClipmapLiveFrameDrawn = clipmapDrawn;",
            "_camera.FarPlane = OrthoSkyFarPlane;",
            "_camera.FarPlane = inputs.RenderDistance * 2f + MathF.Abs(inputs.CameraPosition.Z)" +
            " + 2f * inputs.CellSize;",
            "if (clipmapDrawn)",
            "_terrainClipmap!.Update(new Vector2(inputs.CameraPosition.X, inputs.CameraPosition.Y)," +
            " liveMemoryPolicy: _memoryDistanceAdaptationEnabled && !projectionActive," +
            " liveMemoryGrowthBlocked: LiveMemoryGrowthBlocked);",
            "_camera.FarPlane = Core.WorldData.TerrainClipmap.TerrainClipmapViewPolicy.PerspectiveFarPlane(" +
            "inputs.RenderDistance, inputs.CameraPosition.Z, inputs.CellSize, _terrainClipmap!.Reach);",
            "var proj = _camera.GetProjectionMatrix(aspect);",
            "if (clipmapDrawn)",
            "_terrainClipmap!.PrepareLivePass(_camera, aspect, _camera.FarPlane);",
            "GpuTimestampRegion.TerrainStart",
            "var visibleTerrain = inputs.ShowTerrain && !clipmapDrawn",
            "? _terrain?.Render(viewProjScene, cylinder, sceneRenderOrigin,",
            "if (clipmapDrawn)",
            "visibleTerrain = _terrainClipmap!.Render(viewProjScene, sceneRenderOrigin);");
        Assert.Equal(1, SourceContract.CountOccurrences(frame, "_terrainClipmap!.Update("));
        Assert.Equal(1, SourceContract.CountOccurrences(frame, "_terrainClipmap!.PrepareLivePass("));

        var capture = SourceContract.ReadAppSource("WorldView3DControl.SceneCapture.cs");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(
                capture,
                "private async Task<byte[]?> CaptureSceneCoreAsync",
                "private RendererProfilerScenarioSnapshot BuildProfilerScenarioSnapshot"),
            "_camera.FarPlane = captureInputs.RenderDistance * 2f + MathF.Abs(captureInputs.CameraPosition.Z)" +
            " + 2f * captureInputs.CellSize;",
            "var captureClipmapDrawn = Core.WorldData.TerrainClipmap.TerrainClipmapViewPolicy.CaptureDrawsClipmap(",
            "if (captureClipmapDrawn)",
            "_camera.FarPlane = Core.WorldData.TerrainClipmap.TerrainClipmapViewPolicy.PerspectiveFarPlane(" +
            "captureInputs.RenderDistance, captureInputs.CameraPosition.Z, captureInputs.CellSize," +
            " _terrainClipmap!.ReachFor(new Vector2(captureInputs.CameraPosition.X, captureInputs.CameraPosition.Y)));",
            "var proj = _camera.GetProjectionMatrix(aspect);",
            "_terrainClipmap!.RenderCapture(viewProj, captureRenderOrigin, _camera, aspect, _camera.FarPlane");
        // The capture draws the set and textures the last live frame left, cut into its own list with its own camera:
        // it never refills the grids, never recuts the live pass's list and never takes the live camera's reach.
        Assert.DoesNotContain("_terrainClipmap!.Update(", capture, StringComparison.Ordinal);
        Assert.DoesNotContain("_terrainClipmap?.Update(", capture, StringComparison.Ordinal);
        Assert.DoesNotContain("PrepareLivePass(", capture, StringComparison.Ordinal);
        Assert.DoesNotContain("_terrainClipmap!.Reach)", capture, StringComparison.Ordinal);
    }

    private static string Compact(string source)
    {
        return string.Concat(source.Where(character => !char.IsWhiteSpace(character)));
    }
}