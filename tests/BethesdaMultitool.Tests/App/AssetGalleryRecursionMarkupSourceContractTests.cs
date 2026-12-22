using System.Xml.Linq;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins only the names and the place of the Assets gallery's Include subfolders box (ASSET-RECURSIVE), which runs
///     in no test because the markup and App/** are not compiled into the test framework. The listing is tested for
///     real in AssetGalleryProjectionRecursionTests, the setting in AssetGalleryRecursionTests and the Folder column in
///     AssetGalleryColumnsTests; what the window shows is read by the look.
/// </summary>
public sealed class AssetGalleryRecursionMarkupSourceContractTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>The one resource suffix under the box's Uid: its caption, which is also its accessible name.</summary>
    private static readonly string[] BoxSuffixes = [".Content"];

    [Fact]
    public void GalleryChecksFollowTheNativeRows()
    {
        var document = XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"));
        var gallery = Named(document, "AssetGalleryView");
        var location = Named(document, "GalleryLocation");
        Assert.Same(Named(document, "AssetGalleryHost"), gallery.Parent);
        Assert.Equal("AssetBrowserLayout.LocationBar", location.Parent!.Name.LocalName);
        Assert.Equal("False", Attribute(gallery, "RevealUncheckedCheckForSelection"));

        var detailsCheck = Assert.Single(gallery.Descendants(), element =>
            Attribute(element, "AutomationProperties.AutomationId") == "Assets.Details.Check");
        Assert.Equal("CheckBox", detailsCheck.Name.LocalName);
        Assert.Equal("0", Attribute(detailsCheck, "Grid.Column"));
        Assert.Equal("{x:Bind ExportCheckState, Mode=OneWay}", Attribute(detailsCheck, "CheckBoxState.Value"));
        Assert.Equal("DetailsCheck_Click", Attribute(detailsCheck, "Click"));
    }

    /// <summary>
    ///     Shared's results view holds the search, the filters, Include subfolders, the sort and the line under the
    ///     results; the page's toolbar gives them BMT's names and ids. Include subfolders starts checked (the owner asked
    ///     for on by default) and is disabled, never hidden, where a folder has no subfolder, so the row does not move.
    ///     Near misses: a second box in the markup, a box that starts unchecked, one that comes and goes.
    /// </summary>
    [Fact]
    public void TheBoxAndTheStatusLineAreTheSharedResultsViews()
    {
        var document = XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"));
        Assert.DoesNotContain(document.Descendants(), element =>
            Attribute(element, "RuntimeLocalization.Uid") == "AssetGallery_Recursive");
        Assert.Equal("AssetBrowserLayout.BottomCommands", Named(document, "AssetExportCommands").Parent!.Name.LocalName);

        var toolbar = SourceContract.ReadAppSource("AssetResultsToolbar.cs");
        foreach (var id in new[] { "Assets.Images.Recursive", "Assets.Images.Status", "Assets.Gallery.Sort", "Browser.Search" })
        {
            Assert.Contains($", \"{id}\");", toolbar, StringComparison.Ordinal);
        }

        Assert.Contains("View.Recursive.IsChecked = true;", toolbar, StringComparison.Ordinal);
        var update = SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs"),
            "private void UpdateRecursiveBox()", "\n    }\n");
        Assert.Contains("_results.View.Recursive.IsEnabled =", update, StringComparison.Ordinal);
        Assert.DoesNotContain("Visibility", update, StringComparison.Ordinal);

        Assert.Equal(BoxSuffixes, EnglishResources.All.Keys
            .Where(key => key.StartsWith("AssetGallery_Recursive.", StringComparison.Ordinal))
            .Select(key => key["AssetGallery_Recursive".Length..]));
        Assert.Equal("Include subfolders", EnglishResources.All["AssetGallery_Recursive.Content"]);
    }

    /// <summary>
    ///     The Folder column's header button carries its AutomationId like its siblings, its cell shows the whole path
    ///     as a tooltip as the Source cell does, and the gallery's automation name stays true with subfolders
    ///     included. Near misses: a header the look cannot find by id, a cell whose trimmed path cannot be read.
    /// </summary>
    [Fact]
    public void TheFolderHeaderAndTheGalleryAreNamed()
    {
        var document = XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"));
        var header = Assert.Single(document.Descendants(), element =>
            element.Name.LocalName == "Button" && Attribute(element, "Tag") == "folder");

        Assert.Equal("Assets.Details.Sort.Folder", Attribute(header, "AutomationProperties.AutomationId"));
        var cell = Assert.Single(document.Descendants(), element =>
            element.Name.LocalName == "TextBlock" && Attribute(element, "Tag") == "folder");
        Assert.Equal("{x:Bind FolderText, Mode=OneWay}", Attribute(cell, "ToolTipService.ToolTip"));
        Assert.Equal("Assets listed for the selected folder", EnglishResources.All[
            "AssetGallery_View.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name"]);
    }

    /// <summary>The one element of the markup with the given x:Name.</summary>
    private static XElement Named(XDocument document, string name) =>
        Assert.Single(document.Descendants(), element => (string?)element.Attribute(Xaml + "Name") == name);

    /// <summary>An attribute's value by local name, whatever XML namespace its prefix maps to, or null.</summary>
    private static string? Attribute(XElement element, string localName) =>
        element.Attributes().SingleOrDefault(attribute => attribute.Name.LocalName == localName)?.Value;
}
