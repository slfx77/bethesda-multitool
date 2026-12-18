using System.Xml.Linq;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The DDX to DDS page on Shared's tool page (design DD2). The page cannot be built headless, so its markup and
///     composition are read: the parts are declared in XAML and moved into <c>ToolWorkspace</c> in code.
/// </summary>
public sealed class DdxConverterToolPageSourceContractTests
{
    /// <summary>The closing brace of a member declared at class level.</summary>
    private const string MemberEnd = "\n    }\n";

    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    public void EveryPartIsDeclaredOnceAndTheOldLayoutIsGone()
    {
        var page = XDocument.Parse(SourceContract.ReadAppSource("DdxConverterTab.xaml"));
        Assert.DoesNotContain(page.Descendants(),
            e => e.Name.LocalName is "RecoverySourceBar" or "CollapsiblePanel" or "GridSplitter" or "Border");
        var holder = Named(page, "PartsHolder");
        foreach (var name in new[]
                 {
                     "InputDirectoryTextBox", "BrowseInputButton", "OutputDirectoryTextBox", "BrowseOutputButton",
                     "SelectAllButton", "SelectNoneButton", "FileTableHost", "PreserveStructureCheckBox",
                     "OverwriteExistingCheckBox", "VerboseOutputCheckBox", "CreditText", "RunCommands"
                 })
        {
            Assert.Same(holder, Named(page, name).Parent);
        }

        Assert.NotNull(Named(page, "InputDirectoryTextBox").Attribute("TextChanged"));
        Assert.NotNull(Named(page, "OutputDirectoryTextBox").Attribute("TextChanged"));
        Assert.Same(Named(page, "FileTableHost"), Named(page, "DdxFilesListView").Parent);
        Assert.Equal(["ConversionProgressBar", "CancelButton", "ConvertButton"],
            Named(page, "RunCommands").Elements().Select(e => (string?)e.Attribute(Xaml + "Name")));
    }

    [Fact]
    public void PartsMoveIntoTheToolPageInTheDesignsPlaces()
    {
        var source = SourceContract.ReadAppSource("DdxConverterTab.xaml.cs");
        SourceContract.AssertOrder(source, "InitializeComponent();", "ComposePage(MainWindow.Instance!.Localization);",
            "_dispatcherQueue = DispatcherQueue;");
        var compose = SourceContract.Extract(source, "private void ComposePage(", MemberEnd);
        SourceContract.AssertOrder(compose,
            "PartsHolder.Children.Clear();",
            "new ToolWorkspace(localization, \"Recovery.DdxConverterTab\");",
            "InputDirectoryTextBox, BrowseInputButton);",
            "OutputDirectoryTextBox,",
            "BrowseOutputButton);",
            "page.Bar.Add(SelectAllButton);",
            "page.Bar.Add(SelectNoneButton);",
            "page.Body = FileTableHost;",
            "page.Actions.Children.Add(command);",
            "PanelSection.Untitled(PreserveStructureCheckBox, OverwriteExistingCheckBox,",
            "VerboseOutputCheckBox, CreditText)",
            "Content = page;");
        Assert.Contains("_page.Dispose();", SourceContract.Extract(source, "public void Dispose()", MemberEnd),
            StringComparison.Ordinal);
    }

    [Fact]
    public void TheCountStandsInTheBarAndTheStateInThePageFooter()
    {
        var source = SourceContract.ReadAppSource("DdxConverterTab.xaml.cs");
        Assert.Contains("_page.Bar.Count.Text = total == 0 ? string.Empty : $\"{selected} of {total} files selected\";",
            source, StringComparison.Ordinal);
        Assert.DoesNotContain("StatusTextBlock", source, StringComparison.Ordinal);
        Assert.DoesNotContain("StatusTextHelper", source, StringComparison.Ordinal);
        var show = SourceContract.Extract(source, "private void ShowStatus(string text)", MemberEnd);
        SourceContract.AssertOrder(show, "if (_dispatcherQueue.HasThreadAccess)", "_page.Status.Text = text;",
            "_dispatcherQueue.TryEnqueue(() =>", "_page.Status.Text = text;");
        Assert.Equal(12, SourceContract.CountOccurrences(source, "ShowStatus("));
    }

    private static XElement Named(XDocument page, string name) =>
        Assert.Single(page.Descendants(), e => (string?)e.Attribute(Xaml + "Name") == name);
}
