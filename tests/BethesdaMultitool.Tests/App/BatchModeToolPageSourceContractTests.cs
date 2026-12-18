using System.Xml.Linq;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Batch Dump Analysis on Shared's tool page (design BT2). The page cannot be built headless, so its markup and
///     composition are read: the parts are declared in XAML and moved into <c>ToolWorkspace</c> in code.
/// </summary>
public sealed class BatchModeToolPageSourceContractTests
{
    /// <summary>The closing brace of a member declared at class level.</summary>
    private const string MemberEnd = "\n    }\n";

    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    public void EveryPartIsDeclaredOnceAndTheOldLayoutIsGone()
    {
        var page = XDocument.Parse(SourceContract.ReadAppSource("BatchModeTab.xaml"));
        Assert.DoesNotContain(page.Descendants(),
            e => e.Name.LocalName is "RecoverySourceBar" or "CollapsiblePanel" or "GridSplitter" or "Border");
        var holder = Named(page, "PartsHolder");
        foreach (var name in new[]
                 {
                     "InputDirectoryTextBox", "BrowseInputButton", "OutputDirectoryTextBox", "BrowseOutputButton",
                     "LoadOrderButton", "LoadOrderStatusText", "SelectAllButton", "SelectNoneButton", "FileTableHost",
                     "FileTypeCheckboxPanel", "BatchConvertDdxCheckBox", "BatchSaveAtlasCheckBox", "ThreadsRow",
                     "SkipExistingCheckBox", "BatchVerboseCheckBox", "BatchGenerateReportsCheckBox",
                     "BatchCrossDumpCompareCheckBox", "RunCommands"
                 })
        {
            Assert.Same(holder, Named(page, name).Parent);
        }

        Assert.NotNull(Named(page, "InputDirectoryTextBox").Attribute("TextChanged"));
        Assert.NotNull(Named(page, "OutputDirectoryTextBox").Attribute("TextChanged"));
        Assert.Same(Named(page, "FileTableHost"), Named(page, "DumpFilesListView").Parent);
        Assert.Same(Named(page, "ThreadsRow"), Named(page, "ParallelCountBox").Parent);
        Assert.Equal(["ProgressTextBlock", "BatchProgressBar", "CancelButton", "ExtractButton"],
            Named(page, "RunCommands").Elements().Select(e => (string?)e.Attribute(Xaml + "Name")));
    }

    [Fact]
    public void PartsMoveIntoTheToolPageInTheDesignsPlaces()
    {
        var source = SourceContract.ReadAppSource("BatchModeTab.xaml.cs");
        SourceContract.AssertOrder(source, "InitializeComponent();", "ComposePage(MainWindow.Instance!.Localization);",
            "_dispatcherQueue = DispatcherQueue;");
        var compose = SourceContract.Extract(source, "private void ComposePage(", MemberEnd);
        SourceContract.AssertOrder(compose,
            "PartsHolder.Children.Clear();",
            "new ToolWorkspace(localization, \"Recovery.BatchModeTab\");",
            "InputDirectoryTextBox, BrowseInputButton);",
            "OutputDirectoryTextBox,",
            "BrowseOutputButton);",
            "page.Bar.Add(LoadOrderButton);",
            "page.Bar.Add(LoadOrderStatusText);",
            "page.Bar.Add(SelectAllButton);",
            "page.Bar.Add(SelectNoneButton);",
            "page.Body = FileTableHost;",
            "page.Actions.Children.Add(command);",
            "\"BatchModeTab_FileTypes.Text\"), FileTypeCheckboxPanel)",
            "\"BatchModeTab_Conversion.Text\"), BatchConvertDdxCheckBox,",
            "\"BatchModeTab_Processing.Text\"), ThreadsRow,",
            "Content = page;");
        SourceContract.AssertOrder(SourceContract.Extract(source, "public void Dispose()", MemberEnd),
            "_page.Dispose();", "_disposed = true;");
    }

    private static XElement Named(XDocument page, string name) =>
        Assert.Single(page.Descendants(), e => (string?)e.Attribute(Xaml + "Name") == name);
}
