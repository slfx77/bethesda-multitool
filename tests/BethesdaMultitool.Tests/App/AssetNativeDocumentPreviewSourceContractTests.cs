using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Checks the WinUI-only wiring of the Assets pane's one native document preview (BoS level plan, slice S6), which the
///     portable test target cannot instantiate: one presenter, owned by <c>AssetNativeDocumentPreview</c>; Shadowkey's slots
///     and Brotherhood of Steel levels both adopt through it; a level is routed to it before the classic level probe; and
///     source close and disposal drain it before the source lease and the window graphics go. The level reading, gating and
///     lowering are Core and are tested for real (BosLevelPreviewSourceTests, NativeDocumentLoweringTests).
/// </summary>
public sealed class AssetNativeDocumentPreviewSourceContractTests
{
    /// <summary>The pane creates one native document preview, and only that preview creates a scene presenter.</summary>
    [Fact]
    public void ThePaneOwnsOneNativeDocumentPresenter()
    {
        Assert.Equal(1, SourceContract.CountOccurrences(SourceContract.ReadAppSource("AssetNativeDocumentPreview.cs"),
            "new NativeScenePresenter("));
        Assert.Equal(1, SourceContract.CountOccurrences(SourceContract.ReadAppSource("AssetBrowserTab.NativeDocument.cs"),
            "new AssetNativeDocumentPreview("));
        foreach (var part in new[] { "AssetBrowserTab.Shadowkey.cs", "AssetBrowserTab.NativeDocument.cs", "AssetBrowserTab.xaml.cs" })
        {
            Assert.Equal(0, SourceContract.CountOccurrences(SourceContract.ReadAppSource(part), "new NativeScenePresenter("));
        }
    }

    /// <summary>A Brotherhood of Steel level reaches the native document preview before the mesh and level probes run.</summary>
    [Fact]
    public void ALevelReachesTheNativeDocumentPreviewBeforeTheClassicProbes()
    {
        var show = SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.Preview.cs"),
            "private void ShowPreview(AssetNode node)", "\n    }\n");
        SourceContract.AssertOrder(show,
            "AssetPreviewRouting.Select(_sourceSnapshot, node, _nativeDocument is not null)",
            "if (!SelectNativeDocument(node, surface))",
            "ShowMeshOrLevel(node)");
        var select = SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.NativeDocument.cs"),
            "private bool SelectNativeDocument(AssetNode node, AssetPreviewSurface surface)", "\n    }\n");
        SourceContract.AssertOrder(select,
            "surface == AssetPreviewSurface.BosLevel && SelectBosLevel(preview, node)",
            "surface == AssetPreviewSurface.ShadowkeyPack && SelectShadowkeyPack(preview, node)",
            "preview.QueueClear();");
    }

    /// <summary>Both adapters adopt through the shared preview; a level is prepared, adopted and framed by Core.</summary>
    [Fact]
    public void ShadowkeyAndLevelsAdoptThroughTheSharedPreview()
    {
        var shadowkey = SourceContract.ReadAppSource("AssetBrowserTab.Shadowkey.cs");
        Assert.Contains("await preview.ShowAsync(", shadowkey, StringComparison.Ordinal);
        Assert.DoesNotContain("NativeScenePresenter", shadowkey, StringComparison.Ordinal);
        var level = SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.NativeDocument.cs"),
            "private async Task AdoptBosLevelAsync(", "\n    }\n");
        SourceContract.AssertOrder(level,
            "BosLevelPreviewSource.PrepareAsync(selection.Snapshot, selection.Node, token)",
            "await preview.ShowAsync(",
            "BosLevelPreviewSource.FrameCamera",
            "preview.ApplyActivity();");
    }

    /// <summary>Source close drains the preview before the lease goes; retirement drains before the presenter is disposed.</summary>
    [Fact]
    public void SourceCloseAndRetirementDrainTheSharedPreview()
    {
        var close = SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs"),
            "private async Task CloseSourceCoreAsync(int generation)", "\n    }\n");
        SourceContract.AssertOrder(close, "await ClearNativeDocumentSourceAsync();", "await lease.DisposeAsync();");
        var retire = SourceContract.Extract(SourceContract.ReadAppSource("AssetNativeDocumentPreview.cs"),
            "internal async Task RetireAsync(Action revoke)", "\n    }\n");
        SourceContract.AssertOrder(retire, "await cancellation.CancelAsync();", "revoke();", "await _work;",
            "await _presenter.DisposeAsync();", "IsRetired = true;");
    }
}
