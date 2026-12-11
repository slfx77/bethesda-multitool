using System.Xml.Linq;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the wiring of the extraction's percent and row states in Explore > Assets (AssetExtractionRunView, the
///     results table and the progress bar), which runs in no test because App/** is not compiled into the test
///     framework. The run's states, counts, percent and details are tested for real in AssetExtractionRunTests, and the
///     start reports in AssetSelectionExtractionTests.
/// </summary>
public sealed class AssetExtractionProgressSourceContractTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>
    ///     The bar sits above the status line, beside the buttons, hidden until a run, from 0 to 100, with its own name
    ///     and automation id. Near miss: the bar inside the scrolling settings, out of view during a run.
    /// </summary>
    [Fact]
    public void TheBarSitsAboveTheStatusLine()
    {
        var bar = Named("AssetExtractionProgress");

        Assert.Equal("ProgressBar", bar.Name.LocalName);
        Assert.Equal("AssetExportStatus", (string?)bar.ElementsAfterSelf().First().Attribute(Xaml + "Name"));
        Assert.DoesNotContain(bar.Ancestors(), element => element.Name.LocalName == "ScrollViewer");
        Assert.Equal("Collapsed", Attribute(bar, "Visibility"));
        Assert.Equal("0", Attribute(bar, "Minimum"));
        Assert.Equal("100", Attribute(bar, "Maximum"));
        Assert.Equal("AssetExtract_Progress", Attribute(bar, "RuntimeLocalization.Uid"));
        Assert.Equal("Assets.Extract.Progress", Attribute(bar, "AutomationProperties.AutomationId"));
        Assert.Equal("Extraction progress",
            EnglishResources.All["AssetExtract_Progress.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name"]);
    }

    /// <summary>
    ///     The results table's rows change in place, so every binding that changes is one way (x:Bind is one time by
    ///     default): the root's accessible name, the state and the outcome; the path never changes. The name joins the
    ///     three texts in display order and is raised with them. Near miss: today's one-time template, whose Waiting rows
    ///     would never change.
    /// </summary>
    [Fact]
    public void TheRowsBindTheirChangingTextsOneWay()
    {
        var table = Named("ExtractionProgressTable");
        var template = table.Descendants().Single(element => element.Name.LocalName == "DataTemplate");
        var root = template.Elements().First();
        var texts = root.Elements().Where(element => element.Name.LocalName == "TextBlock")
            .Select(element => Attribute(element, "Text")).ToList();

        Assert.Equal("Assets.Extract.Results", Attribute(table, "AutomationProperties.AutomationId"));
        Assert.Equal("local:ExtractionRow", (string?)template.Attribute(Xaml + "DataType"));
        Assert.Equal("{x:Bind AccessibleName, Mode=OneWay}", Attribute(root, "AutomationProperties.Name"));
        Assert.Equal(["{x:Bind VirtualPath}", "{x:Bind StateText, Mode=OneWay}", "{x:Bind Detail, Mode=OneWay}"],
            texts);

        var row = SourceContract.ReadAppSource("ExtractionRow.cs");
        Assert.Contains("public string AccessibleName => RowAccessibleName.Columns(VirtualPath, StateText, Detail);",
            row, StringComparison.Ordinal);
        Assert.Contains("public override string ToString() => AccessibleName;", row, StringComparison.Ordinal);
        var show = SourceContract.Extract(row, "internal void ShowTexts(string? stateText, string? detail)", "\n    }\n");
        SourceContract.AssertOrder(show, "StateText = stateText;", "Detail = detail;", "nameof(StateText)",
            "nameof(Detail)", "nameof(AccessibleName)");
    }

    /// <summary>
    ///     Every checked file has its Waiting row before the run starts, the table filled with one new collection; the
    ///     run ends its working row afterwards and hides the bar. Near miss: rows added only as results arrive, as before.
    /// </summary>
    [Fact]
    public void TheRowsAreMadeBeforeTheRunStarts()
    {
        var export = SourceContract.ReadAppSource("AssetBrowserTab.Export.cs");
        var extract = SourceContract.Extract(export, "private async Task ExportSelectedAsync()", "\n    }\n");
        SourceContract.AssertOrderIgnoringWhitespace(extract,
            "var runOptions = options with { RecursiveArchiveNodes = selection.CaptureRecursiveArchiveNodes(snapshot) };",
            "var run = _extractionRun.Begin(nodes, verbose, source.SourcePath);", "ShowProgress();",
            "await AssetSelectionExtraction.RunAsync(source, nodes, runOptions, output, overwrite, reports, captureFailure, token, reports);",
            "completed = true;", "_extractionRun.End(completed);", "ShowProgress();");
        Assert.Contains("SetLocalizedAssetExportStatus(\"AssetExport_ProgressPercent\", run.Percent,", extract,
            StringComparison.Ordinal);

        var view = SourceContract.ReadAppSource("AssetExtractionRunView.cs");
        var begin = SourceContract.Extract(view,
            "internal AssetExtractionRun Begin(IReadOnlyList<AssetNode> nodes, bool verbose, string? sourceRoot)",
            "\n    }\n");
        SourceContract.AssertOrder(begin, "new AssetExtractionRun(", "rows.Add(Make(run, row, catalog));",
            "_rows = new ObservableCollection<ExtractionRow>(rows);", "ExtractionProgressTable.ItemsSource = _rows;",
            "AssetExtractionProgress.Visibility = Visibility.Visible;");
        var end = SourceContract.Extract(view, "internal void End(bool completed)", "\n    }\n");
        SourceContract.AssertOrder(end, "run.End(completed)", "ShowPercent();",
            "AssetExtractionProgress.Visibility = Visibility.Collapsed;");
    }

    /// <summary>
    ///     The 150 ms drain hands the view each start and result in the order they were reported, still at most 160 a
    ///     tick, then moves the bar; the queue takes the run's start reports beside its results. Near miss: starts
    ///     dropped, so no row ever shows Working.
    /// </summary>
    [Fact]
    public void TheDrainFeedsStartsAndResults()
    {
        var export = SourceContract.ReadAppSource("AssetBrowserTab.Export.cs");
        var drain = SourceContract.Extract(export, "void Drain()", "timer.Tick += (_, _) => Drain();");
        SourceContract.AssertOrder(drain,
            "for (var batch = 0; batch < 160 && reports.TryDequeue(out var report); batch++)",
            "if (report.Result is { } result) _extractionRun.Finish(result);",
            "else _extractionRun.Start(report.Started);", "_extractionRun.ShowPercent();", "ShowProgress();",
            "timer.Interval = TimeSpan.FromMilliseconds(150);");
        var queue = SourceContract.Extract(export, "private sealed class ExtractionProgress", "\n    }\n");
        SourceContract.AssertOrder(queue, "IProgress<AssetExportResult>, IProgress<int>",
            "public void Report(AssetExportResult value) => Enqueue((-1, value));",
            "public void Report(int value) => Enqueue((value, null));");
    }

    /// <summary>
    ///     A failed row's reason is named inside the opened source when the run makes the row's text, and the view
    ///     logs the whole reason when it shortened it. Near miss: the raw result.Error in the row, as before.
    /// </summary>
    [Fact]
    public void AFailedRowIsShortenedAndLoggedWhole()
    {
        var runRow = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "AssetBrowse",
            "AssetExtractionRunRow.cs");
        SourceContract.AssertOrderIgnoringWhitespace(runRow, "case AssetExtractionRowState.Failed:",
            "return DocumentText.Resource(\"AssetExtract_RowFailed\", DocumentText.Raw(SourcePathDisplay.Shorten(Error ?? string.Empty, sourceRoot)));");

        var view = SourceContract.ReadAppSource("AssetExtractionRunView.cs");
        var finish = SourceContract.Extract(view, "internal void Finish(AssetExportResult result)", "\n    }\n");
        SourceContract.AssertOrder(finish, "run.Finish(result)",
            "!ReferenceEquals(SourcePathDisplay.Shorten(error, run.SourceRoot), error)", "Logger.Instance.Info(");
        Assert.Equal("Failed: {0}", EnglishResources.All["AssetExtract_RowFailed"]);
    }

    /// <summary>The count line is replaced by the percent line, whose key the old one's readers no longer use.</summary>
    [Fact]
    public void ThePercentLineReplacesTheCountLine()
    {
        Assert.False(EnglishResources.All.ContainsKey("AssetExport_Progress"));
        Assert.Equal("{0:P0} done: {1:N0} of {2:N0} files, {3:N0} failed. Source: {4}",
            EnglishResources.All["AssetExport_ProgressPercent"]);
        Assert.DoesNotContain("\"AssetExport_Progress\"", SourceContract.ReadAppSource("AssetBrowserTab.Export.cs"),
            StringComparison.Ordinal);
    }

    /// <summary>The one element of the given x:Name in the Assets markup.</summary>
    private static XElement Named(string name) =>
        Assert.Single(XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml")).Descendants(),
            element => (string?)element.Attribute(Xaml + "Name") == name);

    /// <summary>An attribute's value by local name, whatever XML namespace its prefix maps to, or null.</summary>
    private static string? Attribute(XElement element, string localName) =>
        element.Attributes().SingleOrDefault(attribute => attribute.Name.LocalName == localName)?.Value;
}
