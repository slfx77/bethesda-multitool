using System.Xml.Linq;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Checks the WinUI-only wiring of the Assets pane's one native document preview (BoS level plan, slice S6), which the
///     portable test target cannot instantiate: one presenter, owned by <c>AssetNativeDocumentPreview</c>; Shadowkey's slots
///     adopt through it, routed before the classic probes; Brotherhood of Steel levels no longer do (they show the map
///     card, assets preview rework D2); an adoption's diagnostics go to the log; and source close and disposal drain it
///     before the source lease and the window graphics go. The routing and the log entry are Core and are tested for real
///     (AssetPreviewRoutingTests, NativeDocumentDiagnosticLogTests).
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

    /// <summary>
    ///     The previewed file's map target is resolved first and routes with it; a Shadowkey pack reaches the native
    ///     document preview before the mesh and level probes run, and nothing else does.
    /// </summary>
    [Fact]
    public void AShadowkeyPackReachesTheNativeDocumentPreviewBeforeTheClassicProbes()
    {
        var show = SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.Preview.cs"),
            "private void ShowPreview(AssetNode node, bool forExtraction = false)", "\n    }\n");
        SourceContract.AssertOrder(show,
            "_previewMapTarget = _mapCommand.Resolve(node);",
            "AssetPreviewRouting.Select(_sourceSnapshot, node, _nativeDocument is not null, _previewMapTarget)",
            "ShowMapTarget(node, surface);",
            "if (!SelectNativeDocument(node, surface))",
            "ShowMeshOrLevel(node)");
        var select = SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.NativeDocument.cs"),
            "private bool SelectNativeDocument(AssetNode node, AssetPreviewSurface surface)", "\n    }\n");
        SourceContract.AssertOrder(select,
            "surface == AssetPreviewSurface.ShadowkeyPack && SelectShadowkeyPack(preview, node)",
            "preview.QueueClear();");
    }

    /// <summary>
    ///     Shadowkey adopts through the shared preview; the retired Brotherhood of Steel level preview left no trace in the
    ///     pane (a level opens in the Map Viewer). ⛔ Control: the Shadowkey part still adopts, so the check reads live code.
    /// </summary>
    [Fact]
    public void ShadowkeyAdoptsThroughTheSharedPreview_AndNoLevelDoes()
    {
        var shadowkey = SourceContract.ReadAppSource("AssetBrowserTab.Shadowkey.cs");
        Assert.Contains("await preview.ShowAsync(", shadowkey, StringComparison.Ordinal);
        Assert.DoesNotContain("NativeScenePresenter", shadowkey, StringComparison.Ordinal);
        foreach (var part in new[]
                 {
                     "AssetBrowserTab.NativeDocument.cs", "AssetBrowserTab.Shadowkey.cs", "AssetBrowserTab.Preview.cs",
                     "AssetBrowserTab.xaml.cs", "AssetNativeDocumentPreview.cs"
                 })
        {
            var source = SourceContract.ReadAppSource(part);
            Assert.DoesNotContain("BosLevel", source, StringComparison.Ordinal);
            Assert.DoesNotContain("NativeDocumentLowering", source, StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     An adopted document's diagnostics go to the log, not the pane: ShowAsync writes them through
    ///     NativeDocumentDiagnosticLog with one Logger call, only after TryShowAsync returned true; a source close forgets the
    ///     last adoption, so the next source's first one is written. The pane places no notes control: its only
    ///     expanders are the six groups of the extraction settings, so a seventh fails here.
    /// </summary>
    [Fact]
    public void AdoptedDiagnosticsGoToTheLogAfterTheAdoption()
    {
        var preview = SourceContract.ReadAppSource("AssetNativeDocumentPreview.cs");
        var show = SourceContract.Extract(preview, "internal async Task<bool> ShowAsync(", "\n    }\n");
        SourceContract.AssertOrder(show,
            "var adopted = await _presenter.TryShowAsync(",
            "if (adopted && prepared is { } presentation &&",
            "_diagnosticLog.TryTake(presentation.Document, presentation.SceneIndex, out var entry, out var level)",
            "Core.Diagnostics.Logger.Instance.Log(level, entry);",
            "return adopted;");
        Assert.Equal(1, SourceContract.CountOccurrences(show, "Logger.Instance."));
        var clear = SourceContract.Extract(preview, "internal async Task ClearSourceAsync(Action revoke)", "\n    }\n");
        SourceContract.AssertOrder(clear, "revoke();", "_diagnosticLog.Forget();", "await pending;");

        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var markup = XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"));
        var identities = markup.Descendants()
            .SelectMany(element => new[]
            {
                (string?)element.Attribute(xaml + "Name"), (string?)element.Attribute("AutomationProperties.AutomationId")
            })
            .OfType<string>()
            .ToArray();
        Assert.NotEmpty(identities);
        Assert.DoesNotContain(identities, identity => identity.Contains("Notes", StringComparison.Ordinal));
        Assert.Equal(
            new[]
            {
                "ModelDetails", "RenderPictures", "ArchiveSettings", "TextureSettings", "BitmapSettings", "AudioSettings",
                "VideoSettings", "MeshSettings"
            },
            markup.Descendants().Where(element => element.Name.LocalName is "Expander")
                .Select(element => (string?)element.Attribute(xaml + "Name") ?? string.Empty)
                .ToArray());
        var flyout = Assert.Single(markup.Descendants(), element => element.Name.LocalName is "Flyout");
        Assert.Equal("AssetPreviewPlacementInfo", (string?)flyout.Parent?.Parent?.Attribute(xaml + "Name"));
        Assert.Equal("AssetPreviewPlacementDetail",
            (string?)Assert.Single(flyout.Elements()).Attribute(xaml + "Name"));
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
