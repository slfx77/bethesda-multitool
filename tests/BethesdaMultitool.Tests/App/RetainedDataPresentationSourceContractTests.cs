using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>Guards the WinUI-only activity bridge for retained Data/Maps content and its legacy world renderer.</summary>
public sealed class RetainedDataPresentationSourceContractTests
{
    [Fact]
    public void RetainedDataPaneReceivesShellActivityBeforeItsAncestorIsCollapsed()
    {
        var explore = SourceContract.ReadAppSource("ExploreTab.xaml.cs");
        var registration = SourceContract.Extract(explore,
            "WorkspaceShell.RegisterPane(new ExplorePaneRegistration(ExploreViewPolicy.DataPane",
            "WorkspaceShell.RegisterPane(new ExplorePaneRegistration(ExploreViewPolicy.AssetsPane");
        Assert.Contains("SetPresentationActive: DataBrowser.SetPresentationActive", registration, StringComparison.Ordinal);
        Assert.Contains("SelectVariant: variant => DataBrowser.ShowExploreMaps(variant == \"maps\")",
            registration, StringComparison.Ordinal);

        var shell = SourceContract.ReadSource("shared", "Multitool.Shared", "src", "Slfx77.Multitool.WinUI",
            "Controls", "ExploreShell.cs");
        var reconcile = SourceContract.Extract(shell, "private void ReconcilePresentation()",
            "private ExplorePresentation? ReadEffectivePresentation()");
        SourceContract.AssertOrder(reconcile, "ApplyActivity(pane, false, failures);", "pane.Content.Visibility = visibility;");
        var main = SourceContract.ReadAppSource("MainWindow.xaml.cs");
        Assert.Contains("ExploreTabContent.SetPresentationActive(ReferenceEquals(_activeContent, ExploreTabContent))",
            main, StringComparison.Ordinal);
    }

    [Fact]
    public void SubtabSelectionAndDelayedActorPublicationRetainTheOuterActivityGate()
    {
        var host = SourceContract.ReadAppSource("SingleFileTab.xaml.cs");
        var explore = SourceContract.ReadAppSource("SingleFileTab.Explore.cs");
        var actors = SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs");
        Assert.Contains("private bool _presentationActive = true;", explore, StringComparison.Ordinal);
        var activity = SourceContract.Extract(explore, "internal void SetPresentationActive(bool active)",
            "/// <summary>Identifies the authored Dialogue Views tab");
        SourceContract.AssertOrder(activity, "_retirement?.IsStopping == true", "_presentationActive = active;",
            "UpdatePresentationActivity();");
        Assert.Contains("var actorsActive = _presentationActive && ReferenceEquals(selected, NpcBrowserTab);",
            activity, StringComparison.Ordinal);
        Assert.Contains("NpcSceneViewer.SetPresentationActive(actorsActive);", activity, StringComparison.Ordinal);
        Assert.Contains("_actorGallery?.SetPresentationActive(actorsActive);", activity, StringComparison.Ordinal);
        Assert.Contains("DialogueAudioPanel.SetPresentationActive(_presentationActive && ReferenceEquals(selected, DialogueViewerTab));",
            activity, StringComparison.Ordinal);
        SourceContract.AssertOrder(activity,
            "var mapActive = _presentationActive && ReferenceEquals(selected, WorldMapTab);",
            "WorldView3DControl.SetPresentationActive(mapActive);",
            "_worldProgressActive = mapActive;",
            "RefreshWorldProgress();");
        Assert.Contains("UpdatePresentationActivity();", SourceContract.Extract(host,
            "private async Task HandleSubTabSelectionAsync(", "#endregion"), StringComparison.Ordinal);
        SourceContract.AssertOrder(SourceContract.Extract(host, "private void TrySelectSubTab(AnalysisSubTab tab)", "#endregion"),
            "SubTabView.SelectedItem = item;", "UpdatePresentationActivity();");
        Assert.Contains("UpdatePresentationActivity();", actors, StringComparison.Ordinal);
        Assert.DoesNotContain("NpcSceneViewer.SetPresentationActive(", host, StringComparison.Ordinal);
        Assert.DoesNotContain("NpcSceneViewer.SetPresentationActive(", actors, StringComparison.Ordinal);
        Assert.Contains("_presentationActive && ReferenceEquals(SubTabView.SelectedItem, NpcBrowserTab),",
            actors, StringComparison.Ordinal);
    }

    [Fact]
    public void HiddenWorldSkipsGpuAndCameraWorkAndResumesWithoutAnIdleTimeStep()
    {
        var frame = SourceContract.ReadAppSource("WorldView3DControl.Frame.cs");
        var render = SourceContract.Extract(frame, "private void RenderCallback()", "_commandRecorder12.WaitForFrameSlot();");
        Assert.Contains("if (!_presentationActive || Visibility == Microsoft.UI.Xaml.Visibility.Collapsed)",
            render, StringComparison.Ordinal);
        SourceContract.AssertOrder(render, "if (!_presentationActive", "ReseedFrameClocks();", "return;");

        var lifecycle = SourceContract.ReadAppSource("WorldView3DControl.Lifecycle.cs");
        Assert.Contains("private bool _presentationActive = true;", lifecycle, StringComparison.Ordinal);
        var activity = SourceContract.Extract(lifecycle, "internal void SetPresentationActive(bool active)", "private void OnLoaded(");
        SourceContract.AssertOrder(activity, "_renderRetirement.IsStopping", "_presentationActive = active;",
            "ReseedFrameClocks();", "_frameDeltaFilter.Reset();");
        Assert.Contains("_performanceSampler.Reset();", activity, StringComparison.Ordinal);
        Assert.Contains("_profileAccumulator.ResetForSceneLoad();", activity, StringComparison.Ordinal);
        Assert.Contains("_controller.ClearKeys();", activity, StringComparison.Ordinal);
        Assert.Contains("RenderPanel.ReleasePointerCaptures();", activity, StringComparison.Ordinal);
        Assert.DoesNotContain("Dispose", activity, StringComparison.Ordinal);
        Assert.DoesNotContain("ResetData", activity, StringComparison.Ordinal);
        Assert.DoesNotContain("ResetCamera", activity, StringComparison.Ordinal);
        Assert.DoesNotContain("DetachRenderLoop", activity, StringComparison.Ordinal);
    }

    [Fact]
    public void IndependentSceneCapturesDoNotRequireLivePresentation()
    {
        var capture = SourceContract.ReadAppSource("WorldView3DControl.SceneCapture.cs");
        var topDown = SourceContract.ReadAppSource("WorldView3DControl.TopDown.cs");
        Assert.DoesNotContain("_presentationActive", capture, StringComparison.Ordinal);
        Assert.DoesNotContain("_presentationActive", topDown, StringComparison.Ordinal);
        Assert.Contains("ITopDownSceneRenderer.RenderTopDownAsync(", topDown, StringComparison.Ordinal);
        Assert.Contains("internal async Task<byte[]?> Profiler_CaptureSceneAsync(", capture, StringComparison.Ordinal);
        Assert.Contains("DetachRenderLoop();", capture, StringComparison.Ordinal);
        Assert.Contains("AttachRenderLoop();", capture, StringComparison.Ordinal);
    }
}
