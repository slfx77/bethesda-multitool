using System.Xml.Linq;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>Checks the retained Recovery pages that the portable test target cannot instantiate.</summary>
public sealed class RecoveryWorkspaceSourceContractTests
{
    [Theory]
    [InlineData("SingleFileTab.xaml", "MinidumpPathTextBox")]
    [InlineData("BatchModeTab.xaml", "InputDirectoryTextBox")]
    [InlineData("DdxConverterTab.xaml", "InputDirectoryTextBox")]
    [InlineData("DmpToEsmConverterTab.xaml", "DmpPathTextBox")]
    [InlineData("RepackerTab.xaml", "SourcePathTextBox")]
    public void RecoveryPageKeepsItsInputAboveTheCollapsibleOptions(string pageName, string pathName)
    {
        var page = XDocument.Parse(SourceContract.ReadAppSource(pageName));
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var header = Assert.Single(page.Descendants().Where(e => e.Name.LocalName == "RecoverySourceBar"));
        var path = Assert.Single(header.Descendants().Where(e => (string?)e.Attribute(xaml + "Name") == pathName));
        Assert.NotNull(path.Attribute("TextChanged"));
        Assert.Contains(header.Descendants(), e => e.Name.LocalName == "AppBarButton" && e.Attribute("Click") is not null);
        var options = Assert.Single(page.Descendants().Where(e => (string?)e.Attribute(xaml + "Name") == "ToolOptionsPanel"));
        Assert.Equal("CollapsiblePanel", options.Name.LocalName);
        Assert.Same(header.Parent, options.Parent);
        Assert.True((int?)options.Attribute("Grid.Row") > ((int?)header.Attribute("Grid.Row") ?? 0));
    }

    [Fact]
    public void LinkedDumpBorrowsCoverageAndDefersItsHexOverlayWithTheSource()
    {
        var link = SourceContract.ReadAppSource("SingleFileTab.Explore.cs");
        SourceContract.AssertOrder(link, "_session.Open(dump.FilePath", "_session.CoverageResult = explore._session.CoverageResult",
            "HexViewer.DeferData(", "HexViewer.AddCoverageGapRegionsAsync(", "HexViewer.EnsureDataLoadedAsync()");
        var control = SourceContract.ReadAppSource("HexViewerControl.xaml.cs");
        var load = SourceContract.Extract(control, "internal Task EnsureDataLoadedAsync()", "public void AddCoverageGapRegions(");
        SourceContract.AssertOrder(load, "_dataManager.LoadAsync(", "_pendingData = null", "_dataManager.AddCoverageGapRegionsAsync(",
            "generation != _sourceGeneration", "InitializeAfterLoad();");
    }
}
