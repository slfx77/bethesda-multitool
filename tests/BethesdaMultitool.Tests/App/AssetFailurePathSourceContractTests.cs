// SPDX-License-Identifier: 0BSD
using System.Text.RegularExpressions;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     ASSET-FAILURE-PATH (look 111's D6): the window code that shows a reader's failure in Explore > Assets, on a gallery
///     tile or in Model Tools hands the message to SourcePathDisplay (through the panes' ShownMessage helpers, the tile's
///     AssetModelTileDiagnostic.RenderFailed or SourcePathDisplay.Shorten) before showing it, and the log keeps what it
///     shortened. The rule itself is tested for real in SourcePathDisplayTests and AssetFailureTextTests; this pins
///     only the wiring, which runs in no test because App/** is not compiled into the test framework.
/// </summary>
public sealed class AssetFailurePathSourceContractTests
{
    /// <summary>The files whose failure text this package routes.</summary>
    private static readonly string[] Files =
    [
        "AssetBrowserTab.xaml.cs", "AssetBrowserTab.Preview.cs", "AssetBrowserTab.Export.cs",
        "AssetBrowserTab.Shadowkey.cs", "AssetBrowserTab.Explore.cs", "AssetModelThumbnailProducer.cs",
        "NifConverterTab.xaml.cs", "NifConverterWorkflowService.cs", "AssetConsoleChecks.cs",
        "AssetConsoleFormatPresenter.cs", "AssetExtractionRunView.cs", "AssetPapyrusPreview.cs",
        "AssetModelDetailsPanel.cs", "AssetViewCapture.cs"
    ];

    /// <summary>The calls and assignments that put text in front of a person in those files.</summary>
    private static readonly string[] Sinks =
    [
        "SetPreviewStatus(", "SetAssetExportStatus(", "RuntimeLocalization.SetRaw(NativeAudioStatus,",
        "RuntimeLocalization.SetText(NativeDocumentStatus,", "RuntimeLocalization.SetText(AssetPreviewStatusText,",
        "RuntimeLocalization.SetText(ImagePaletteSourceText,", "DocumentText.Raw(", "errors.Add(",
        "\"AssetGallery_ModelRenderFailed\"", "StatusTextBlock.Text =", "NifViewerFileCount.Text =",
        "SetNifViewerFallbackStatusAsync(", "NifViewerAnimationLoadStatusText.Text =", "file.Status =",
        "RuntimeLocalization.SetText(ConsoleCensusText,", "\"AssetExtract_RowFailed\"", "new ExtractionRow(",
        "ShowTexts(", "SetPapyrusStatus(", "SetModelStatus(", "\"AssetPreview_SaveViewFailed\"",
        "\"AssetModel_SpritesFailed\""
    ];

    /// <summary>An exception's message handed to the rule, which is the one allowed way to show it.</summary>
    private static readonly Regex Routed = new(@"(ShownMessage|Shorten|RenderFailed)\(\w+\.Message\b",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>An exception's message as it is.</summary>
    private static readonly Regex RawMessage = new(@"\.Message\b", RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <summary>
    ///     No statement that shows text passes an exception's message through as it is. Near miss: the code of build 69
    ///     to 71 (SetPreviewStatus(exception.Message), StatusTextBlock.Text = error.Message, the tile's
    ///     DocumentText.Resource("AssetGallery_ModelRenderFailed", failure.Message) and others) fails here.
    /// </summary>
    [Fact]
    public void NoShownTextPassesARawExceptionMessage()
    {
        var found = new List<string>();
        foreach (var file in Files)
        {
            var source = SourceContract.ReadAppSource(file);
            foreach (var sink in Sinks)
            {
                for (var start = source.IndexOf(sink, StringComparison.Ordinal); start >= 0;
                     start = source.IndexOf(sink, start + sink.Length, StringComparison.Ordinal))
                {
                    var end = source.IndexOf(';', start);
                    var statement = source[start..(end < 0 ? source.Length : end)];
                    if (RawMessage.IsMatch(Routed.Replace(statement, string.Empty)))
                    {
                        found.Add(file + ": " + statement);
                    }
                }
            }
        }

        Assert.Empty(found);
    }

    /// <summary>
    ///     Look 111's own route: the preview's failed model line names the file inside the source, the log keeping the
    ///     reason whole, and the pane's helper logs a message it shortened before returning it. Near miss: the reason
    ///     passed to AssetPreview_ModelUnavailable unchanged.
    /// </summary>
    [Fact]
    public void TheFailedModelPreviewLineIsShortened()
    {
        var tab = SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs");
        var show = SourceContract.Extract(tab, "private void ShowMeshOrLevel(AssetNode node)", "\n    }\n");
        var failed = SourceContract.Extract(show, "if (scene is null)", "return;");
        SourceContract.AssertOrder(failed, "else", "reason = ShownMessage(reason);",
            "\"AssetPreview_ModelUnavailable\"");

        var helper = SourceContract.Extract(tab, "private string ShownMessage(string message)", "\n    }\n");
        SourceContract.AssertOrder(helper, "SourcePathDisplay.Shorten(message, _session?.SourcePath)",
            "Logger.Instance.Info(", "return shown;");
        Assert.Contains("SetPreviewStatus(ShownMessage(message));", tab, StringComparison.Ordinal);
        Assert.Contains("RuntimeLocalization.SetRaw(NativeAudioStatus, TextBlock.TextProperty, ShownMessage(message));",
            tab, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A gallery tile's failure text and the Details view's Source tooltip are named inside the opened source; the
    ///     classic mesh tile is given the source too, and its reader's failure is logged whole before the tile shows it
    ///     shortened. Near misses: the tooltip bound to Node.Source as it is; a classic failure that reaches no log.
    /// </summary>
    [Fact]
    public void TheTileAndTheSourceTooltipNameTheFileInsideTheSource()
    {
        var producer = SourceContract.ReadAppSource("AssetModelThumbnailProducer.cs");
        Assert.Contains("AssetModelTileDiagnostic.RenderFailed(failure.Message, source.SourcePath)", producer,
            StringComparison.Ordinal);
        SourceContract.AssertOrder(producer,
            "if (classic is { Outcome: ClassicMeshTileOutcome.Failed, Detail: { } detail })",
            "\"[AssetBrowser] Classic model tile failed for {0}: {1}\"",
            "ClassicMeshThumbnailSource.Unprepared(classic, source.SourcePath)");

        var item = SourceContract.ReadAppSource("AssetGalleryItem.cs");
        Assert.Contains("public string SourcePath => SourcePathDisplay.Shorten(Node.Source, SourceRoot);", item,
            StringComparison.Ordinal);
        var create = SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs"),
            "private AssetGalleryItem CreateGalleryTile(AssetNode node)", "\n    }\n");
        Assert.Contains("SourceRoot = _session?.SourcePath", create, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A family animation that fails to load in the Assets pane reaches the viewer's status with its local paths
    ///     named inside the source. Near miss: the loader's failure passed on unchanged.
    /// </summary>
    [Fact]
    public void AFailedAssetsAnimationLoadIsShortened()
    {
        var source = SourceContract.ReadAppSource("AssetBrowserTab.ModelAnimation.cs");
        SourceContract.AssertOrder(source, "LoadModelFamilyAnimationAsync(", "WithModelAnimationSourceAsync(scene,",
            "AssetNifModelAnimation.Load(", "DiscoverModelFamilyAnimationsAsync(", "WithModelAnimationSourceAsync(scene,",
            "AssetNifModelAnimation.Discover(");
        var read = SourceContract.Extract(source, "private async Task<T> WithModelAnimationSourceAsync<T>(", "\n    }\n");
        SourceContract.AssertOrder(read, "read(source, cancellation.Token)", "var shown = ShownMessage(failure.Message);",
            "throw new IOException(shown, failure);");
    }

    /// <summary>
    ///     A Daggerfall quest page's status logs, whole, each reason the page shows without its local paths, before the
    ///     page is built (which reasons those are is tested for real in AssetFailureTextTests). Near miss: the status
    ///     page built with no log line, as before.
    /// </summary>
    [Fact]
    public void AQuestPageLogsTheReasonsItShortened()
    {
        var status = SourceContract.Extract(SourceContract.ReadAppSource("DaggerfallQuestPageHost.cs"),
            "private StructuredDocument StatusPage(", "\n    }\n");
        SourceContract.AssertOrder(status, "DaggerfallQuestPageStatus.ShortenedReasons(other)",
            "Logger.Instance.Info(", "DaggerfallQuestPageStatus.StatusDocument(other, _identity)");
    }

    /// <summary>
    ///     Model Tools' Animation list names each KF's source inside the opened folder or archive: the rows are built
    ///     with the opened source, the row and the selected KF's line show the shortened text, and the whole label
    ///     stays the load's identity check. Near miss: the row bound to Source as it is (the full drive path under the
    ///     line the selection shows).
    /// </summary>
    [Fact]
    public void ModelToolsAnimationRowsNameTheirSourceInsideTheOpenedSource()
    {
        var tab = SourceContract.ReadAppSource("NifConverterTab.xaml.cs");
        Assert.Contains("NifConverterViewModel.BuildAnimationCatalogItems(catalog, _nifViewer.CurrentPath)", tab,
            StringComparison.Ordinal);
        Assert.Contains("{selected.SizeDisplay}\\n{selected.SourceDisplay}", tab, StringComparison.Ordinal);
        Assert.Contains("string.Equals(asset.Source, selected.Source, StringComparison.OrdinalIgnoreCase)", tab,
            StringComparison.Ordinal);
        Assert.Contains("SourceDisplay = SourcePathDisplay.Shorten(asset.Source, sourceRoot)",
            SourceContract.ReadAppSource("NifConverterViewModel.cs"), StringComparison.Ordinal);
        var markup = SourceContract.ReadAppSource("NifConverterTab.xaml");
        Assert.Contains("Text=\"{Binding SourceDisplay}\"", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Text=\"{Binding Source}\"", markup, StringComparison.Ordinal);
    }
}
