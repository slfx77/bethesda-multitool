using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The 2D map's Rendered models fixes of December 19 that run only in the app window: an abandoned overlay pass is
///     never shown (the layer blinked), the load counts reach the bottom-left status line, and the toggle follows the
///     3D view's backend after it was handed over. The counts and texts themselves are tested in Core
///     (MapLoadProgressTests); the pass's abandoned flag in WorldRenderStats and StreamingQuiescence.
/// </summary>
public sealed class WorldMapLoadStatusSourceContractTests
{
    [Fact]
    public void An_abandoned_pass_keeps_the_overlay_shown_before_it()
    {
        var source = SourceContract.ReadAppSource("WorldMapControl.TopDown.cs");
        var request = SourceContract.Extract(source, "if (render is null)", "var bmp = CanvasBitmap.CreateFromBytes(");

        SourceContract.AssertOrder(request,
            "if (render.ReferencesAbandoned)",
            "outcome = \"references-abandoned\";",
            "_topDownIncomplete = true;",
            "return;",
            "_topDownGroundWait.ShouldHold(render.GroundCellsPending)");
    }

    [Fact]
    public void The_pass_reports_its_abandoned_flag_and_cull_count()
    {
        var source = SourceContract.ReadAppSource("WorldView3DControl.TopDown.cs");

        SourceContract.AssertOrder(source,
            "var referencesAbandoned = referenceStats.ReferencePassAbandoned;",
            "var referencesToShow = Math.Max(0, referenceStats.ReferenceCandidates - referenceStats.ReferenceCulled);",
            "waterNotDrawnReason, groundCellsPending, referencesAbandoned, referencesToShow);");
    }

    [Fact]
    public void The_live_overlay_limits_mesh_uploads_without_limiting_export_tiles()
    {
        var map = SourceContract.ReadAppSource("WorldMapControl.TopDown.cs");
        var export = SourceContract.ReadAppSource("WorldMapControl.Export.cs");
        var renderer = SourceContract.ReadAppSource("WorldView3DControl.TopDown.cs");

        Assert.Contains("interactiveOverlay: true", map, StringComparison.Ordinal);
        Assert.DoesNotContain("interactiveOverlay: true", export, StringComparison.Ordinal);
        SourceContract.AssertContainsIgnoringWhitespace(
            "maxMeshUploads: interactiveOverlay ? InteractiveTopDownMaxMeshUploadsPerPass : int.MaxValue", renderer);
    }

    [Fact]
    public void Load_counts_go_to_the_status_line_from_the_timer_and_each_pass()
    {
        var streaming = SourceContract.ReadAppSource("WorldMapControl.TerrainStreaming.cs");
        var tick = SourceContract.Extract(streaming, "private void ViewportRebuildTimer_Tick(",
            "private void ReportLoadProgress()");
        Assert.Contains("ReportLoadProgress();", tick, StringComparison.Ordinal);
        SourceContract.AssertOrder(streaming,
            "_pendingCellApplies.Enqueue((cacheGen, cell));",
            "Interlocked.Decrement(ref cellsToBuild.Value);",
            "Volatile.Write(ref cellsToBuild.Value, 0);");

        var report = SourceContract.Extract(streaming, "private void ReportLoadProgress()",
            "private void DrainPendingCellApplies()");
        SourceContract.AssertOrder(report,
            "if (_lastLoadProgress == progress) return;",
            "if (!progress.IsLoaded && now - _lastLoadProgressTick < LoadProgressIntervalMs) return;",
            "LoadProgressChanged(progress);");

        var topDown = SourceContract.ReadAppSource("WorldMapControl.TopDown.cs");
        SourceContract.AssertOrder(topDown,
            "if (_topDownIncomplete) EnsureViewportTimerRunning();",
            "ReportLoadProgress();");

        var tab = SourceContract.ReadAppSource("SingleFileTab.xaml.cs");
        SourceContract.AssertOrder(tab,
            "WorldMapControl.LoadProgressChanged += progress => ReportWorldProgress(progress, is3D: false);",
            "WorldView3DControl.LoadProgressChanged += progress => ReportWorldProgress(progress, is3D: true);");

        var maps = SourceContract.ReadAppSource("SingleFileTab.WorldMap.cs");
        SourceContract.AssertOrder(maps,
            "if (!CanReportWorldProgress(is3D)",
            "CaptureStatus()?.WithAuthority(",
            "generation == Volatile.Read(ref _worldMapLoadGeneration)",
            "scene == WorldView3DControl.Profiler_SceneLoadStamps.Generation",
            ".SetStatusResource(status.Key, status.Arguments);");
    }

    [Fact]
    public void A_new_scene_resets_the_live_counts_and_samples_only_presented_frames_at_the_settlement_cadence()
    {
        var profiling = SourceContract.ReadAppSource("WorldView3DControl.Profiling.cs");
        SourceContract.AssertOrder(profiling,
            "private int BeginSceneSelection()",
            "_sceneSettlement = new SceneSettlementMonitor();",
            "RefreshLoadProgress();",
            "_sceneFirstPresentedTimestamp = 0;");

        var monitor = SourceContract.ReadAppSource("WorldView3DControl.SceneCapture.cs");
        SourceContract.AssertOrder(monitor,
            "private void ObserveSceneSettlement()",
            "_sceneFirstPresentedTimestamp == 0 || !_sceneSettlement.IsSampleDue(timestamp)",
            "_sceneSettlement.Observe(",
            "MapLoadProgress.FromLiveFrame(",
            "_showTerrain && !_terrainClipmapLiveFrameDrawn && _selectedInterior is null",
            "_showReferences ? _references?.LastStats : null",
            "if (_lastLoadProgress == progress) return;",
            "LoadProgressChanged(progress);");
    }

    [Fact]
    public void Auto_open_defers_checking_rendered_models_until_the_provider_is_ready()
    {
        var tab = SourceContract.ReadAppSource("SingleFileTab.xaml.cs");
        var autoOpen = SourceContract.Extract(tab, "if (Program.AutoRenderedModels", "[AutoOpen] done:");
        Assert.Contains("WorldMapControl.RequestRenderedObjectsWhenAvailable(cancellationToken);", autoOpen,
            StringComparison.Ordinal);
        Assert.DoesNotContain("await", autoOpen, StringComparison.Ordinal);

        var map = SourceContract.ReadAppSource("WorldMapControl.TopDown.cs");
        SourceContract.AssertOrder(map,
            "_startupRenderedObjectsRequest = cancellationToken;",
            "UpdateRenderedObjectsAvailability();",
            "RenderedObjectsCheckBox.IsEnabled = available;",
            "if (available && _startupRenderedObjectsRequest is { } request)",
            "_startupRenderedObjectsRequest = null;",
            "if (!request.IsCancellationRequested)",
            "RenderedObjectsCheckBox.IsChecked = true;");
    }

    [Fact]
    public void The_rendered_models_toggle_follows_the_3D_backend_after_handover()
    {
        var map = SourceContract.ReadAppSource("WorldMapControl.xaml.cs");
        var setter = SourceContract.Extract(map, "internal ITopDownSceneRenderer? TopDownProvider",
            "private void TopDownProvider_CanRenderTopDownChanged(");
        SourceContract.AssertOrder(setter,
            "_topDownProvider.CanRenderTopDownChanged -= TopDownProvider_CanRenderTopDownChanged;",
            "value.CanRenderTopDownChanged += TopDownProvider_CanRenderTopDownChanged;",
            "UpdateRenderedObjectsAvailability();");

        var pipeline = SourceContract.ReadAppSource("WorldView3DControl.Pipeline.cs");
        var init = SourceContract.Extract(pipeline, "private void TryInitReferencePipeline(",
            "internal string? TryResolveFallbackMeshPath(");
        Assert.Contains("RaiseCanRenderTopDownChanged();", init, StringComparison.Ordinal);
        var dispose = SourceContract.Extract(pipeline, "private void DisposeReferencePipeline(",
            "private ResolvedViewerDetail ResolveViewerDetail(");
        SourceContract.AssertOrder(dispose, "_references = null;", "if (hadReferences) RaiseCanRenderTopDownChanged();");
    }
}
