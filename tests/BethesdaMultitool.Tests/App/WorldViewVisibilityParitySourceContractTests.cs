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

        // FO76-TERRLOD 4.13: the near terrain's exit-margin predicate and the distant terrain lane ride inside the same
        // parent decision; the lane's own gate (TerrainLodViewPolicy.CaptureDrawsLane, tested headless) needs the
        // Terrain parent too.
        Assert.Contains(
            "if(captureTerrainEnabled){_terrain!.Render(viewProj,cylinder,captureRenderOrigin," +
            "captureTerrainLodDrawn?_terrainLod!.DrawsCell:null);" +
            "if(captureTerrainLodDrawn){_terrainLod!.Render(viewProj,captureRenderOrigin,_terrain!.IsCellResident);}}",
            compact,
            StringComparison.Ordinal);
        Assert.Contains(
            "varcaptureTerrainLodDrawn=Core.WorldData.TerrainLod.TerrainLodViewPolicy.CaptureDrawsLane(" +
            "captureInputs.ShowTerrain,_terrainisnotnull,_terrainLod?.IsLoaded==true,_terrainLodLiveFrameDrawn);",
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

        // FO76-TERRLOD 4.13: the distant terrain lane's stats join under TerrainLodViewPolicy.GateStats (tested
        // headless: null unless terrain is shown and the last live frame drew the lane).
        Assert.Contains(
            "StreamingQuiescence.IsQuiesced(" +
            "_showReferences?_references?.LastStats:null," +
            "terrain:_showTerrain?_terrain?.LastStats:null,strict:true," +
            "terrainLod:Core.WorldData.TerrainLod.TerrainLodViewPolicy.GateStats(" +
            "_showTerrain,_terrainLodLiveFrameDrawn,_terrainLod?.LastStats));",
            hooksCompact,
            StringComparison.Ordinal);
        Assert.Contains(
            "CaptureSceneCensus.From(" +
            "_showReferences?_references?.LastStats:null," +
            "_showTerrain?_terrain?.LastStats:null," +
            "Core.WorldData.TerrainLod.TerrainLodViewPolicy.GateStats(" +
            "_showTerrain,_terrainLodLiveFrameDrawn,_terrainLod?.LastStats));",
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
        Assert.Contains(
            "varcaptureTerrainStats=captureTerrainEnabled?_terrain!.LastStats:null;",
            coreCompact,
            StringComparison.Ordinal);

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
        // FO76-TERRLOD 4.13: the distant terrain line shows the lane's counters only while the last live frame drew it
        // (a projection frame or hidden terrain leaves them retained, not current).
        Assert.Contains(
            "if(_terrainLodLiveFrameDrawn&&_terrainLodis{IsLoaded:true}terrainLod)",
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
    ///     FO76-TERRLOD 4.13: the distant terrain lane's construction guard, live frame order, capture far plane, cell-grid
    ///     hooks and teardown order. D3D12 ordering and lifetime wiring in the Windows-only partials, which no headless test
    ///     can run (the lane's own gates are TerrainLodViewPolicy's, tested headless). Near misses: the lane built for
    ///     every game; Update after the far plane or the projection (a stale reach), or after the near render (the exit
    ///     margin asks last frame's drawn set); the lane drawn outside the terrain timestamp region; the capture far plane
    ///     not overridden (the distant ground clipped); the lane loaded before the near terrain's grid, or left loaded in
    ///     an interior; the lane disposed after the near terrain whose texture resolver it borrows.
    /// </summary>
    [Fact]
    public void DistantTerrainLaneIsBuiltForFallout76AloneAndWiredInFrameAndTeardownOrder()
    {
        var assets = SourceContract.ReadAppSource("WorldView3DControl.Assets.cs");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(assets, "private void RebuildAssetPipelines()", "TryInitReferencePipeline("),
            "_terrain = terrain12;",
            "if (_data.Game == BethesdaMultitool.Core.Games.BethesdaGame.Fallout76 &&" +
            " _terrain is not null && _textureResolver12 is not null)",
            "var terrainLod12 = new BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.TerrainLodRenderer12(",
            "_terrainLod = terrainLod12;");
        Assert.Equal(1, SourceContract.CountOccurrences(assets, "D3D12.TerrainLodRenderer12("));
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(assets, "private void RetireAssetPipelines()", "private void RebuildAssetPipelines()"),
            "_commandRecorder12?.WaitForGpuIdle();",
            "_terrainLod?.Dispose();",
            "_terrainLod = null;",
            "_terrainLodLiveFrameDrawn = false;",
            "_terrain?.Dispose();",
            "_textureResolver12?.Dispose();");

        var lifecycle = SourceContract.ReadAppSource("WorldView3DControl.Lifecycle.cs");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(lifecycle, "private void DisposeRenderResources()", "DisposeD3D12Backend();"),
            "_commandRecorder12?.WaitForGpuIdle();",
            "_terrainLod?.Dispose();",
            "_terrainLod = null;",
            "_terrainLodLiveFrameDrawn = false;",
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

        var frame = SourceContract.ReadAppSource("WorldView3DControl.Frame.cs");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(
                frame,
                "var terrainLodDrawn = Core.WorldData.TerrainLod.TerrainLodViewPolicy.LiveFrameDrawsLane(",
                "GpuTimestampRegion.TerrainEnd"),
            "_terrainLodLiveFrameDrawn = terrainLodDrawn;",
            "_camera.FarPlane = OrthoSkyFarPlane;",
            "_camera.FarPlane = inputs.RenderDistance * 2f + MathF.Abs(inputs.CameraPosition.Z)" +
            " + 2f * inputs.CellSize;",
            "if (terrainLodDrawn)",
            "_terrainLod!.Update(new Vector2(inputs.CameraPosition.X, inputs.CameraPosition.Y), inputs.RenderDistance," +
            " _terrain!.IsCellResident);",
            "_camera.FarPlane = Core.WorldData.TerrainLod.TerrainLodViewPolicy.PerspectiveFarPlane(" +
            "inputs.RenderDistance, inputs.CameraPosition.Z, inputs.CellSize, _terrainLod!.Reach);",
            "var proj = _camera.GetProjectionMatrix(aspect);",
            "GpuTimestampRegion.TerrainStart",
            "_terrain?.Render(viewProjScene, cylinder, sceneRenderOrigin, terrainLodDrawn ? _terrainLod!.DrawsCell : null)",
            "if (terrainLodDrawn)",
            "_terrainLod!.Render(viewProjScene, sceneRenderOrigin, _terrain!.IsCellResident);");
        Assert.Equal(1, SourceContract.CountOccurrences(frame, "_terrainLod!.Update("));

        var capture = SourceContract.ReadAppSource("WorldView3DControl.SceneCapture.cs");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(
                capture,
                "private async Task<byte[]?> CaptureSceneCoreAsync",
                "private RendererProfilerScenarioSnapshot BuildProfilerScenarioSnapshot"),
            "_camera.FarPlane = captureInputs.RenderDistance * 2f + MathF.Abs(captureInputs.CameraPosition.Z)" +
            " + 2f * captureInputs.CellSize;",
            "if (captureTerrainLodDrawn)",
            "_camera.FarPlane = Core.WorldData.TerrainLod.TerrainLodViewPolicy.PerspectiveFarPlane(" +
            "captureInputs.RenderDistance, captureInputs.CameraPosition.Z, captureInputs.CellSize, _terrainLod!.Reach);",
            "var proj = _camera.GetProjectionMatrix(aspect);");
        // The capture draws the last live frame's drawn set; it never plans or uploads the lane itself.
        Assert.DoesNotContain("_terrainLod!.Update(", capture, StringComparison.Ordinal);
        Assert.DoesNotContain("_terrainLod?.Update(", capture, StringComparison.Ordinal);
    }

    private static string Compact(string source)
    {
        return string.Concat(source.Where(character => !char.IsWhiteSpace(character)));
    }
}