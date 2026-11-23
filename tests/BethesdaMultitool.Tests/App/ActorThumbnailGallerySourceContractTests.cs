using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins only the Actors-tab wiring of the thumbnail gallery (plan slice A3) that cannot run headless, because App/**
///     is not compiled into the test framework: every foreground composition holds tiles back, the tile loader drains
///     before its actor service is released, the gallery is published inside the list's refresh guard, and teardown waits
///     for the drain before the analysis session closes. The rules themselves are tested for real in
///     ActorTileSchedulerTests, ActorTileLatencyTests and DeferredDisposalTests.
/// </summary>
public sealed class ActorThumbnailGallerySourceContractTests
{
    /// <summary>The 3D load, its compatibility export, both file exports and batches all compose behind a tile hold.</summary>
    [Fact]
    public void EveryForegroundCompositionHoldsTilesBack()
    {
        var host = SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs");

        var load = SourceContract.Extract(host,
            "private async Task LoadNpcIntoViewerAsync(", "private async void NpcRenderOption_Changed(");
        SourceContract.AssertOrder(load,
            "var options = BuildNpcPreviewOptions();",
            "using (HoldActorTiles())",
            "BuildViewerSceneAsync(",
            "NpcSceneViewer.SetScene(scene)",
            "using (HoldActorTiles())",
            "service.ExportViewerSceneToGlb(scene, forCompatibilityPreview: true)");

        var export = SourceContract.Extract(host,
            "private async void NpcExportGlb_Click(", "private async void NpcRenderPng_Click(");
        SourceContract.AssertOrder(export, "using (HoldActorTiles())", "NpcBrowserWorkflowService.BuildGlbAsync(");

        var render = SourceContract.Extract(host, "private async void NpcRenderPng_Click(", "#endregion");
        SourceContract.AssertOrder(render, "using (HoldActorTiles())", "NpcBrowserWorkflowService.RenderPngViewsAsync(");

        var batch = SourceContract.Extract(host,
            "private async Task RunBatchOperationAsync(", "private void SetNpcBatchButtonsEnabled(");
        SourceContract.AssertOrder(batch, "using (HoldActorTiles())", "await work(progress, batchCts.Token);");
    }

    /// <summary>
    ///     Source replacement withdraws the Assets pane's lent actor source (plan slice A9), detaches the gallery, and
    ///     releases the service only after the load, the tile drain and the Assets pane's scene builds.
    /// </summary>
    [Theory]
    [InlineData("private void ResetNpcBrowser()", "private static string EscapeJsString(")]
    public void TheTileLoaderDrainsBeforeTheActorServiceIsReleased(string start, string end)
    {
        var body = SourceContract.Extract(SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs"), start, end);

        SourceContract.AssertOrderIgnoringWhitespace(body,
            "_npcBrowserService = null;",
            "var assetRetirement = RetireAssetActorSource();",
            "var tileRetirement = _actorGallery?.Detach();",
            "var animationReads = _npcAnimationReads.RetireAsync();",
            "DeferredDisposal.DisposeAfter(service, ReportRetainedActorService, _npcViewerLoadTask, tileRetirement, " +
            "assetRetirement, animationReads);");
        Assert.DoesNotContain("service?.Dispose()", body, StringComparison.Ordinal);
        Assert.DoesNotContain(".ContinueWith(", body, StringComparison.Ordinal);
    }

    /// <summary>The gallery receives the list's rows and restored selection while synthetic selection events are ignored.</summary>
    [Fact]
    public void TheGalleryIsPublishedInsideTheListRefreshGuard()
    {
        var apply = SourceContract.Extract(SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs"),
            "private void ApplyNpcListState(", "private void NpcSearchBox_TextChanged(");

        SourceContract.AssertOrder(apply,
            "_npcListRefreshInProgress = true;",
            "NpcListView.SelectedItem = state.RestoredSelection;",
            "ActorGallery?.Publish(state.Items, state.RestoredSelection);",
            "_npcListRefreshInProgress = false;");
    }

    /// <summary>Final close retains the exact service until every actor consumer has completed retirement.</summary>
    [Fact]
    public void FinalCloseAwaitsTheTileDrainBeforeReleasingTheActorService()
    {
        var body = SourceContract.Extract(SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs"),
            "private async Task RetireNpcServiceAsync()", "private void ResetNpcBrowser()");
        SourceContract.AssertOrder(body,
            "if (!_npcNativeResourcesRetired)",
            "_npcAssetSourceRetirement ??= _assetActorSource?.RetireAsync() ?? Task.CompletedTask;",
            "_ = RetireAssetActorSource();",
            "await DisposeActorGalleryAsync();",
            "await _npcAssetSourceRetirement;",
            "await _npcAnimationReads.RetireAsync();",
            "_npcBrowserService?.Dispose();",
            "_npcBrowserService = null;");
        Assert.DoesNotContain("DeferredDisposal", body, StringComparison.Ordinal);
    }
}
