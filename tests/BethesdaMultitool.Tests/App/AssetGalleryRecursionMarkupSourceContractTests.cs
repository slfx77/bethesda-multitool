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
    public void NarrowSortAndGalleryChecksFollowTheNativeRows()
    {
        var document = XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"));
        var sort = Assert.Single(document.Descendants(), element =>
            Attribute(element, "AutomationProperties.AutomationId") == "Assets.Gallery.Sort");
        Assert.Equal("Center", Attribute(sort, "VerticalAlignment"));
        Assert.Equal("32", Attribute(sort, "Height"));
        var filters = Named(document, "AssetGalleryFilter");
        var tree = Named(document, "FileTreeToggle");
        Assert.Equal("BrowserFilterToolbar.TrailingCommand", sort.Parent!.Name.LocalName);
        Assert.Equal("BrowserFilterToolbar.LeadingCommand", tree.Parent!.Name.LocalName);
        Assert.Same(filters, sort.Parent.Parent);
        Assert.Same(filters, tree.Parent.Parent);

        var gallery = Named(document, "AssetGalleryView");
        var location = Named(document, "GalleryLocation");
        Assert.Same(Named(document, "AssetGalleryHost"), gallery.Parent);
        Assert.Same(gallery.Parent, filters.Parent);
        Assert.Same(Named(document, "AssetColumns"), location.Parent);
        Assert.Equal("0", Attribute(location, "Grid.Row"));
        Assert.Equal("6", Attribute(location, "Grid.ColumnSpan"));
        Assert.Equal("True", Attribute(location, "InlineSelection"));
        Assert.Equal("1", Attribute(gallery, "Grid.Row"));
        Assert.Equal("False", Attribute(gallery, "RevealUncheckedCheckForSelection"));

        var detailsCheck = Assert.Single(gallery.Descendants(), element =>
            Attribute(element, "AutomationProperties.AutomationId") == "Assets.Details.Check");
        Assert.Equal("CheckBox", detailsCheck.Name.LocalName);
        Assert.Equal("0", Attribute(detailsCheck, "Grid.Column"));
        Assert.Equal("{x:Bind ExportCheckState, Mode=OneWay}", Attribute(detailsCheck, "CheckBoxState.Value"));
        Assert.Equal("DetailsCheck_Click", Attribute(detailsCheck, "Click"));
    }

    /// <summary>
    ///     The box sits under the results, at row 2 of the gallery host, and the count is no longer beside it: the count
    ///     is the first part of the page's one status line at the left end of the command row, one line trimmed to the
    ///     room the commands leave (design-claude's shape of December 21; build 19's look had found the count squeezed
    ///     to five short lines beside the box). The box starts checked (the owner asked for on by default), is named
    ///     through its Uid and carries its AutomationId and Click handler; it starts collapsed until a scope with a
    ///     subfolder is shown. Near misses: a box in the Filters flyout (hidden behind a button), a count that wraps,
    ///     a box that starts unchecked, and a box with no accessible name.
    /// </summary>
    [Fact]
    public void TheBoxSitsUnderTheResultsAndTheCountOnTheCommandRow()
    {
        var document = XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"));
        var box = Named(document, "GalleryRecursiveCheck");
        var status = Named(document, "AssetGalleryStatusText");
        var commands = Named(document, "AssetExportCommands");
        var host = box.Parent!;
        var row = status.Parent!;

        Assert.Equal("CheckBox", box.Name.LocalName);
        Assert.Equal("2", Attribute(box, "Grid.Row"));
        Assert.Equal("AssetGalleryHost", (string?)host.Attribute(Xaml + "Name"));
        Assert.Equal("Grid", row.Name.LocalName);
        // The row spans the side strip's column like the location bar, so the two right ends line up (design-claude, 7e20).
        Assert.Equal("6", Attribute(row, "Grid.ColumnSpan"));
        Assert.Same(row, commands.Parent);
        // A StackPanel lays out exactly what it measures, so the last command meets the row's right end (design-claude, ab4b).
        Assert.Equal("StackPanel", commands.Name.LocalName);
        Assert.Equal(new[] { status, commands }, row.Elements().Where(element =>
            !element.Name.LocalName.Contains('.', StringComparison.Ordinal)).ToArray());
        Assert.Null(Attribute(status, "Grid.Column"));
        Assert.Equal("1", Attribute(commands, "Grid.Column"));
        Assert.Equal("NoWrap", Attribute(status, "TextWrapping"));
        Assert.Equal("CharacterEllipsis", Attribute(status, "TextTrimming"));
        Assert.Null(Attribute(box, "Grid.Column"));
        Assert.Equal("True", Attribute(box, "IsChecked"));
        // Hidden until a scope with a subfolder is shown (AssetGalleryRecursion.AppliesTo).
        Assert.Equal("Collapsed", Attribute(box, "Visibility"));
        Assert.Equal("GalleryRecursive_Click", Attribute(box, "Click"));
        Assert.Equal("AssetGallery_Recursive", Attribute(box, "RuntimeLocalization.Uid"));
        Assert.Equal("Assets.Images.Recursive", Attribute(box, "AutomationProperties.AutomationId"));
        Assert.Equal("Assets.Images.Status", Attribute(status, "AutomationProperties.AutomationId"));
        // A polite live region: the gallery raises one LiveRegionChanged per change of the count text.
        Assert.Equal("Polite", Attribute(status, "AutomationProperties.LiveSetting"));
        Assert.DoesNotContain(box.Ancestors(), element => element.Name.LocalName.EndsWith(".Filters",
            StringComparison.Ordinal));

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
