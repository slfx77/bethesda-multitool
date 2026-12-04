using System.Xml.Linq;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The two record browsers' item style (TabStyles.xaml's BrowserTreeViewItemStyle): WinUI 2.3.6's TreeViewItem
///     template with the selection fill and outline moved onto a Border placed at the row's indentation and kept 16 px
///     clear of the scroll bar, the row's click area unchanged. A source contract because XAML markup and a control
///     template cannot run headless (App/** is compiled by no test). It pins ten of the eleven edits made to the
///     copied template, not the whole template, so that an update of the copy from a newer Windows App SDK keeps them;
///     the eleventh (the selection indicator reads App.xaml's own keys) is AppThemeBlockSourceContractTests'.
/// </summary>
public sealed class BrowserTreeItemStyleSourceContractTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>The x:Name of the Records tab's tree and of the Dialogue tab's tree.</summary>
    private static readonly string[] TreeNames = ["EsmTreeView", "DialoguePickerTree"];

    private const string IndentationBinding =
        "{Binding RelativeSource={RelativeSource TemplatedParent}, Path=TreeViewItemTemplateSettings.Indentation}";

    /// <summary>
    ///     Ten of the eleven edits: (1) the key and TargetType; (2) the template's TargetType; (3) the root grid is
    ///     Transparent (hit-testable) and keeps the original margin, so the click area is the original's; (4) its
    ///     Padding is 0;
    ///     (5) it has no border of its own; (6) a SelectionVisuals grid keeps 12 px clear on the right (16 with the
    ///     root's 4) and holds (7) the SelectionBackground Border at the indentation, with the templated fill, outline
    ///     and corner, and (8) the selection pill at the indentation; (9) MultiSelectGrid takes the old presenter
    ///     padding and the same right inset, its Padding binding kept; (10) every Background and BorderBrush setter of
    ///     the states targets SelectionBackground (seven each), none the root.
    /// </summary>
    [Fact]
    public void Selection_fill_and_outline_start_at_the_indentation_and_stop_before_the_scroll_bar()
    {
        var style = XDocument.Parse(SourceContract.ReadAppSource("TabStyles.xaml")).Descendants()
            .Single(element => element.Name.LocalName == "Style" &&
                               (string?)element.Attribute(Xaml + "Key") == "BrowserTreeViewItemStyle");
        Assert.Equal("TreeViewItem", Attribute(style, "TargetType"));
        Assert.Equal("{StaticResource DefaultListViewItemStyle}", Attribute(style, "BasedOn"));

        var template = Assert.Single(style.Descendants(), element => element.Name.LocalName == "ControlTemplate");
        Assert.Equal("TreeViewItem", Attribute(template, "TargetType"));

        var outer = Named(template, "ContentPresenterGrid");
        Assert.Equal("Transparent", Attribute(outer, "Background"));
        Assert.Equal("{ThemeResource TreeViewItemPresenterMargin}", Attribute(outer, "Margin"));
        Assert.Equal("0", Attribute(outer, "Padding"));
        Assert.Null(Attribute(outer, "BorderBrush"));
        Assert.Null(Attribute(outer, "BorderThickness"));

        var visuals = Named(template, "SelectionVisuals");
        Assert.Equal("0,0,12,0", Attribute(visuals, "Margin"));
        Assert.Same(outer, visuals.Parent);

        var fill = Named(template, "SelectionBackground");
        Assert.Equal("Border", fill.Name.LocalName);
        Assert.Same(visuals, fill.Parent);
        Assert.Equal(IndentationBinding, Attribute(fill, "Margin"));
        Assert.Equal("{TemplateBinding Background}", Attribute(fill, "Background"));
        Assert.Equal("{TemplateBinding BorderBrush}", Attribute(fill, "BorderBrush"));
        Assert.Equal("{TemplateBinding BorderThickness}", Attribute(fill, "BorderThickness"));

        var pill = Named(template, "SelectionIndicator");
        Assert.Same(visuals, pill.Parent);
        Assert.Equal(IndentationBinding, Attribute(pill, "Margin"));

        var content = Named(template, "MultiSelectGrid");
        Assert.Equal("0,3,12,5", Attribute(content, "Margin"));
        Assert.Equal(IndentationBinding, Attribute(content, "Padding"));

        var targets = template.Descendants().Where(element => element.Name.LocalName == "Setter")
            .Select(setter => Attribute(setter, "Target")).ToList();
        Assert.DoesNotContain("ContentPresenterGrid.Background", targets);
        Assert.DoesNotContain("ContentPresenterGrid.BorderBrush", targets);
        Assert.Equal(7, targets.Count(target => target == "SelectionBackground.Background"));
        Assert.Equal(7, targets.Count(target => target == "SelectionBackground.BorderBrush"));
    }

    /// <summary>
    ///     Both browser trees take the style, and each item template's detail keeps 8 px before the count column.
    /// </summary>
    [Fact]
    public void Both_trees_use_the_style_and_pad_their_detail()
    {
        var page = XDocument.Parse(SourceContract.ReadAppSource("SingleFileTab.xaml"));
        foreach (var name in TreeNames)
        {
            var tree = Tree(page, name);
            Assert.Equal("{StaticResource BrowserTreeViewItemStyle}", Attribute(tree, "ItemContainerStyle"));

            var detail = tree.Descendants().Single(element => element.Name.LocalName == "TextBlock" &&
                Attribute(element, "Text") == "{Binding Content.Detail}");
            var margin = Attribute(detail, "Margin");
            Assert.NotNull(margin);
            Assert.EndsWith(",8,0", margin, StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     Design P3 section 3.3 as the review ruled it (S7): both item templates bind CountText in the LAST column,
    ///     at least 56 px wide and growing with scaled text (Auto, MinWidth 56), right aligned with 12 px to the
    ///     row's end, raw to UI Automation (the row's name says the count in words). Near misses: the count still in
    ///     the name or the detail (no CountText binding), a fixed width that cuts "23,693" at 150 % text, a column
    ///     with no minimum (short counts no longer line up), a left-aligned count, or a count read twice.
    /// </summary>
    [Fact]
    public void Both_trees_bind_their_count_in_a_fixed_right_column()
    {
        var page = XDocument.Parse(SourceContract.ReadAppSource("SingleFileTab.xaml"));
        foreach (var name in TreeNames)
        {
            var template = Tree(page, name).Descendants().Single(element => element.Name.LocalName == "DataTemplate");
            var columns = template.Descendants().Where(element => element.Name.LocalName == "ColumnDefinition")
                .ToArray();
            Assert.Equal("Auto", Attribute(columns[^1], "Width"));
            Assert.Equal("56", Attribute(columns[^1], "MinWidth"));

            var count = template.Descendants().Single(element => element.Name.LocalName == "TextBlock" &&
                Attribute(element, "Text") == "{Binding Content.CountText}");
            Assert.Equal((columns.Length - 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                Attribute(count, "Grid.Column"));
            Assert.Equal("Right", Attribute(count, "HorizontalAlignment"));
            Assert.Equal("0,0,12,0", Attribute(count, "Margin"));
            Assert.Equal("Raw", Attribute(count, "AutomationProperties.AccessibilityView"));
        }
    }

    /// <summary>
    ///     Look 147's A1: the Dialogue picker's detail is capped on its own TextBlock (MaxWidth 120, trimmed by an
    ///     ellipsis, its whole text in a tooltip the trim handler enables while it is trimmed), in an Auto column with
    ///     no cap of its own, beside the name's star column. Build 87 capped only the ColumnDefinition: that column
    ///     still took a 200 px Van Buren detail, the name's star column got no room, so no speaker name was drawn, and
    ///     the count ran past the row. Near miss: the column's cap with an uncapped TextBlock.
    /// </summary>
    [Fact]
    public void The_pickers_detail_is_capped_on_its_own_text()
    {
        var page = XDocument.Parse(SourceContract.ReadAppSource("SingleFileTab.xaml"));
        var template = Tree(page, "DialoguePickerTree").Descendants()
            .Single(element => element.Name.LocalName == "DataTemplate");
        var columns = template.Descendants().Where(element => element.Name.LocalName == "ColumnDefinition")
            .ToArray();
        var name = template.Descendants().Single(element => element.Name.LocalName == "TextBlock" &&
            Attribute(element, "Text") == "{Binding Content.DisplayName}");
        var detail = template.Descendants().Single(element => element.Name.LocalName == "TextBlock" &&
            Attribute(element, "Text") == "{Binding Content.Detail}");

        Assert.Equal("120", Attribute(detail, "MaxWidth"));
        Assert.Equal("CharacterEllipsis", Attribute(detail, "TextTrimming"));
        Assert.Equal("BrowserTreeName_IsTextTrimmedChanged", Attribute(detail, "IsTextTrimmedChanged"));
        var tip = Assert.Single(detail.Descendants(), element => element.Name.LocalName == "ToolTip");
        Assert.Equal("{Binding Content.Detail}", Attribute(tip, "Content"));
        Assert.Equal("False", Attribute(tip, "IsEnabled"));

        var detailColumn = columns[Column(detail)];
        Assert.Equal("Auto", Attribute(detailColumn, "Width"));
        Assert.Null(Attribute(detailColumn, "MaxWidth"));
        Assert.Equal("*", Attribute(columns[Column(name)], "Width"));
    }

    /// <summary>The column an element sits in: its Grid.Column, 0 when it sets none.</summary>
    private static int Column(XElement element) =>
        int.Parse(Attribute(element, "Grid.Column") ?? "0", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The TreeView whose x:Name is <paramref name="name" />.</summary>
    private static XElement Tree(XDocument page, string name) =>
        page.Descendants().Single(element => element.Name.LocalName == "TreeView" &&
                                             (string?)element.Attribute(Xaml + "Name") == name);

    /// <summary>The one element under <paramref name="owner" /> whose x:Name is <paramref name="name" />.</summary>
    private static XElement Named(XElement owner, string name) =>
        owner.Descendants().Single(element => (string?)element.Attribute(Xaml + "Name") == name);

    /// <summary>An attribute's value by local name, whatever XML namespace its prefix maps to, or null.</summary>
    private static string? Attribute(XElement element, string localName) =>
        element.Attributes().SingleOrDefault(attribute => attribute.Name.LocalName == localName)?.Value;
}
