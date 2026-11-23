using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>Pins Windows-only lifetime wiring; prerequisite, failure and retry behavior runs in SingleFileRetirementTests.</summary>
public sealed class SingleFileShutdownSourceContractTests
{
    [Fact]
    public void FinalOwnerAwaitsWorldAndActorRetirementBeforeTheOriginalSession()
    {
        var source = SourceContract.ReadAppSource("SingleFileTab.xaml.cs");
        var owners = SourceContract.Extract(source, "private SingleFileRetirement CreateRetirement()", 
            "private static Task RetireSynchronous(");
        SourceContract.AssertOrder(owners, "DrainClosingProducersAsync", "DialogueAudioPanel.DisposeAsync()",
            "MusicRecordPanel.DisposeAsync()", "RetireWorldViewerAsync", "DisposeNpcViewerResources",
            "RetireNpcServiceAsync", "HexViewer.DisposeAsync()", "_session.Dispose");
        Assert.Contains("WindowResourcesRetired => _retirement?.IsRetired == true", source, StringComparison.Ordinal);
        var world = SourceContract.Extract(source, "private async Task RetireWorldViewerAsync()", 
            "private async Task DisposeAndReportAsync()");
        SourceContract.AssertOrder(world, "WorldMapControl.TopDownProvider = null;",
            "await WorldView3DControl.DisposeAsync();", "if (!WorldView3DControl.RenderResourcesRetired)", "throw ");
    }

    [Fact]
    public void FinalCloseClosesProducerAdmissionAndWaitsForNoncancelableStartup()
    {
        var source = SourceContract.ReadAppSource("SingleFileTab.xaml.cs");
        var drain = SourceContract.Extract(source, "private async Task DrainClosingProducersAsync()", "#endregion");
        SourceContract.AssertOrder(drain, "_npcViewerDisposed = true;", "_tasks.Dispose();",
            "_npcOperations.RetireAsync()", "await _tasks.CancelAllAndDrainAsync();",
            "await CancelNpcViewerLoadAndDrainAsync();", "await initialization;", "await npcOperations;",
            "await paneOperations;");
        Assert.DoesNotContain("_session.Dispose", drain, StringComparison.Ordinal);
        Assert.DoesNotContain("SingleFileTab_Unloaded", source, StringComparison.Ordinal);
        Assert.Contains("if (_retirement?.IsStopping == true) return;", source, StringComparison.Ordinal);
        Assert.Contains("await RunPaneOperationAsync(() => AnalyzeCurrentSourceCoreAsync(cancellationToken));",
            source, StringComparison.Ordinal);
        Assert.Contains("await RunPaneOperationAsync(ParseCurrentSourceAsync);", source, StringComparison.Ordinal);
    }

    [Fact]
    public void ActorCloseChecksActualViewportRetirementBeforePublishingReadiness()
    {
        var actor = SourceContract.Extract(SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs"),
            "private void DisposeNpcViewerResources()", "private async Task RetireNpcServiceAsync()");
        SourceContract.AssertOrder(actor, "NpcSceneViewer.Dispose();", "if (!NpcSceneViewer.NativeResourcesRetired)",
            "throw ", "NpcModelViewer.Close();", "_webViewInitialized = false;", "_npcNativeResourcesRetired = true;");
        var viewer = SourceContract.ReadAppSource("BethesdaSceneViewerControl.xaml.cs");
        SourceContract.AssertContainsIgnoringWhitespace(
            "NativeResourcesRetired => _disposed && (Viewport.Session is null or " +
            "{ IsRetired: true, IsOperating: false, RetirementPending: false, CleanupPending: false, " +
            "Surface: null, Graphics: null })", viewer);
    }
}
