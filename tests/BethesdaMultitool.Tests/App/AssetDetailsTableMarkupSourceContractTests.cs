using System.Xml.Linq;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the asset gallery's Details markup to its Core column model. A source contract because the markup cannot
///     run headless (App/** is not compiled into the test target). <c>AssetGalleryTable</c> finds the header buttons
///     and row cells by their Tag and refuses to construct when a column has no header, so markup that drifts from
///     <see cref="AssetGalleryColumns.All" /> must fail here rather than when the tab opens.
/// </summary>
public sealed class AssetDetailsTableMarkupSourceContractTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>
    ///     The gallery requests loader results in List mode, and its header holds one sort button per column, in
    ///     order, each bound to the column's resources and carrying a sort glyph but no Shared SortProperty.
    /// </summary>
    [Fact]
    public void Header_HasOneSortButtonPerColumnBoundToItsResources()
    {
        var gallery = Gallery();
        Assert.Equal("True", Attribute(gallery, "RequestsThumbnailsInList"));
        var header = Assert.Single(PropertyElement(gallery, "ThumbnailGallery.ListHeader").Elements());
        Assert.Equal("AssetDetailsHeader", (string?)header.Attribute(Xaml + "Name"));

        var buttons = header.Elements().Where(element => element.Name.LocalName == "Button").ToArray();

        // Native tab order follows the declaration order; it should follow the visual Details order too.
        var order = AssetGalleryColumns.OrderForDetails(AssetGalleryColumns.All);
        Assert.Equal(order.Select(AssetGalleryColumns.Id), buttons.Select(button => Attribute(button, "Tag")));
        foreach (var (column, button) in order.Zip(buttons))
        {
            Assert.Equal(AssetGalleryColumns.SortUid(column), Attribute(button, "RuntimeLocalization.Uid"));
            // Shared's table header look; the button fills its column, so its cell's hover fills it too.
            Assert.Equal("{StaticResource MultitoolSortableColumnHeaderButtonStyle}", Attribute(button, "Style"));
            Assert.Null(Attribute(button, "HorizontalAlignment"));
            // A SortProperty would make Shared's table sort the item view itself, beside BMT's sort.
            Assert.Null(Attribute(button, "FileTableBehavior.SortProperty"));
            var content = Assert.Single(button.Elements());
            var caption = Assert.Single(content.Elements(), element => element.Name.LocalName == "TextBlock");
            Assert.Equal(AssetGalleryColumns.HeaderUid(column), Attribute(caption, "RuntimeLocalization.Uid"));
            Assert.Single(content.Elements(), element => element.Name.LocalName == "FontIcon");
        }
    }

    /// <summary>
    ///     The row template is a Shared table row of one tagged cell per column, in order. The name cell comes first
    ///     and its first child is the name, because the table's cell Copy reads the first text among the children that
    ///     span the pointer's column; its export check is wired through the gallery's current-tile gates.
    /// </summary>
    [Fact]
    public void RowTemplate_HasOneCellPerColumnWithTheNameReadFirst()
    {
        var template = Assert.Single(PropertyElement(Gallery(), "ThumbnailGallery.ListItemTemplate").Elements());
        Assert.Equal("local:AssetGalleryItem", (string?)template.Attribute(Xaml + "DataType"));
        var row = Assert.Single(template.Elements());
        Assert.Equal("True", Attribute(row, "FileTableBehavior.IsRow"));

        var cells = row.Elements().ToArray();

        Assert.Equal(AssetGalleryColumns.All.Select(AssetGalleryColumns.Id), cells.Select(cell => Attribute(cell, "Tag")));
        var name = cells[0].Elements().First(element => !element.Name.LocalName.Contains('.', StringComparison.Ordinal));
        Assert.Equal("TextBlock", name.Name.LocalName);
        const string fullName = "{x:Bind DisplayName, Mode=OneWay}";
        Assert.Equal(fullName, Attribute(name, "FileNameLabel.Source"));
        Assert.Equal(fullName, Attribute(name, "AutomationProperties.Name"));
        Assert.Equal(fullName, Attribute(name, "ToolTipService.ToolTip"));
        var check = Assert.Single(cells[0].Elements(), element => element.Name.LocalName == "CheckBox");
        Assert.Equal("DetailsCheck_Loaded", Attribute(check, "Loaded"));
        Assert.Equal("DetailsCheck_Click", Attribute(check, "Click"));
        Assert.NotNull(Attribute(check, "AutomationProperties.Name"));
    }

    /// <summary>
    ///     The row places its own columns when it loads. Shared's table never gives a row its columns, and the item view's
    ///     phase-zero notification for a container the gallery has just created or re-templated does not expose the row
    ///     that container then shows, so without this handler those rows keep every cell in one column: names, dates,
    ///     types and sources drawn over each other at the left edge, sizes at the right (GUI review of 2026-10-12).
    /// </summary>
    [Fact]
    public void RowTemplate_PlacesItsColumnsWhenItLoads()
    {
        var template = Assert.Single(PropertyElement(Gallery(), "ThumbnailGallery.ListItemTemplate").Elements());
        var row = Assert.Single(template.Elements());

        Assert.Equal("True", Attribute(row, "FileTableBehavior.IsRow"));
        Assert.Equal("DetailsRow_Loaded", Attribute(row, "Loaded"));
    }

    /// <summary>The asset gallery element of the Assets pane.</summary>
    private static XElement Gallery() => XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"))
        .Descendants()
        .Single(element => element.Name.LocalName == "ThumbnailGallery" &&
                           (string?)element.Attribute(Xaml + "Name") == "AssetGalleryView");

    /// <summary>The one property element of the given local name directly under <paramref name="owner" />.</summary>
    private static XElement PropertyElement(XElement owner, string localName) =>
        Assert.Single(owner.Elements(), element => element.Name.LocalName == localName);

    /// <summary>An attribute's value by local name, whatever XML namespace its prefix maps to, or null.</summary>
    private static string? Attribute(XElement element, string localName) =>
        element.Attributes().SingleOrDefault(attribute => attribute.Name.LocalName == localName)?.Value;
}
