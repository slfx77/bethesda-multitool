using System.Globalization;
using System.Xml.Linq;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The Dialogue tab's response rows show selection as an outline around the whole card (TabStyles.xaml's
///     DialogueResponseItemStyle), not as the short bar WinUI's presenter draws at the card's left edge (owner,
///     2026-12-07), and keyboard focus stays a different mark. A source contract, CLAUDE.md's last resort: a control
///     template and its visual states run only in the WinUI process, and App/** is compiled by no test.
/// </summary>
public sealed class DialogueResponseItemStyleSourceContractTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>The outline's key per selected state: WinUI's own list keys, which App.xaml redirects in Dark and Light.</summary>
    private static readonly (string State, string Key)[] OutlineStates =
    [
        ("Selected", "ListViewItemSelectionIndicatorBrush"),
        ("PointerOverSelected", "ListViewItemSelectionIndicatorPointerOverBrush"),
        ("PressedSelected", "ListViewItemSelectionIndicatorPressedBrush")
    ];

    private static readonly string[] UnselectedStates = ["Normal", "PointerOver", "Pressed"];

    /// <summary>The response list takes the style and stays single-select. Near miss: the style defined and used by no list.</summary>
    [Fact]
    public void The_response_list_takes_the_style()
    {
        var page = XDocument.Parse(SourceContract.ReadAppSource("SingleFileTab.xaml"));
        var list = page.Descendants().Single(element => element.Name.LocalName == "ListView" &&
                                                        (string?)element.Attribute(Xaml + "Name") == "DialogueConversationList");

        Assert.Equal("{StaticResource DialogueResponseItemStyle}", Attribute(list, "ItemContainerStyle"));
        Assert.Equal("Single", Attribute(list, "SelectionMode"));
    }

    /// <summary>
    ///     The outline is a 2 px Border with the card's own inset and corner, above the content (a row's band covers
    ///     the padding), with no brush until the row is selected; each selected state gives it the list's selection
    ///     color, no other state does, and nothing draws the bar: no ListViewItemPresenter and no SelectionIndicator.
    ///     Near misses: the presenter kept with its bar; an outline every row has; an outline under the content.
    /// </summary>
    [Fact]
    public void Selection_is_an_outline_around_the_whole_card_and_no_bar()
    {
        var style = Style();
        Assert.Equal("ListViewItem", Attribute(style, "TargetType"));
        Assert.Equal("{StaticResource DefaultListViewItemStyle}", Attribute(style, "BasedOn"));

        var template = Template(style);
        Assert.DoesNotContain(template.Descendants(), static element => element.Name.LocalName == "ListViewItemPresenter");
        Assert.DoesNotContain(template.Descendants(),
            static element => (string?)element.Attribute(Xaml + "Name") == "SelectionIndicator");

        var card = Named(template, "RowBackplate");
        var content = Named(template, "ContentPresenter");
        var outline = Named(template, "SelectionOutline");
        Assert.Equal("Border", outline.Name.LocalName);
        Assert.Equal("2", Attribute(outline, "BorderThickness"));
        Assert.Null(Attribute(outline, "BorderBrush"));
        Assert.Null(Attribute(outline, "Background"));
        Assert.Equal("4,2,4,2", Attribute(card, "Margin"));
        Assert.Equal(Attribute(card, "Margin"), Attribute(outline, "Margin"));
        Assert.Equal("{ThemeResource ListViewItemCornerRadius}", Attribute(card, "CornerRadius"));
        Assert.Equal(Attribute(card, "CornerRadius"), Attribute(outline, "CornerRadius"));
        Assert.Equal("False", Attribute(outline, "IsHitTestVisible"));
        Assert.Same(content.Parent, outline.Parent);
        Assert.Same(content.Parent, card.Parent);
        Assert.True(card.IsBefore(content));
        Assert.True(content.IsBefore(outline));
        Assert.Equal("{TemplateBinding Padding}", Attribute(content, "Margin"));

        foreach (var (state, key) in OutlineStates)
        {
            var brush = Assert.Single(State(template, state).Descendants(),
                static setter => Attribute(setter, "Target") == "SelectionOutline.BorderBrush");
            Assert.Equal("{ThemeResource " + key + "}", Attribute(brush, "Value"));
        }

        foreach (var state in UnselectedStates)
        {
            Assert.DoesNotContain(State(template, state).Descendants(),
                static setter => Attribute(setter, "Target") == "SelectionOutline.BorderBrush");
        }
    }

    /// <summary>
    ///     Every color a state sets is a theme resource (light, dark and high contrast each answer), and the template
    ///     states no color literal. Near miss: an accent written as a hex color, which high contrast would not replace.
    /// </summary>
    [Fact]
    public void Every_state_color_is_a_theme_resource()
    {
        var template = Template(Style());
        var setters = template.Descendants().Where(static element => element.Name.LocalName == "Setter").ToList();

        Assert.Equal(14, setters.Count);
        Assert.All(setters, static setter =>
            Assert.StartsWith("{ThemeResource ", Attribute(setter, "Value"), StringComparison.Ordinal));
        Assert.DoesNotContain(template.DescendantsAndSelf().SelectMany(static element => element.Attributes()),
            static attribute => attribute.Value.StartsWith('#'));
    }

    /// <summary>
    ///     Keyboard focus is the system focus rectangle on the outline's element, drawn inside the outline with one
    ///     pixel between them (margin 3, outline 2), so a row that is selected, focused or both shows which. Near
    ///     misses: the system focus visual turned off; the rectangle drawn over the outline (a margin of 2 or less).
    /// </summary>
    [Fact]
    public void Keyboard_focus_is_the_system_rectangle_inside_the_outline()
    {
        var style = Style();
        var template = Template(style);
        var margin = Assert.Single(style.Elements(), static element =>
            element.Name.LocalName == "Setter" && Attribute(element, "Property") == "FocusVisualMargin");
        var target = Assert.Single(template.Descendants(),
            static element => Attribute(element, "Control.IsTemplateFocusTarget") == "True");

        Assert.Equal("SelectionOutline", (string?)target.Attribute(Xaml + "Name"));
        Assert.Equal("{TemplateBinding FocusVisualMargin}", Attribute(target, "FocusVisualMargin"));
        Assert.Equal("{TemplateBinding FocusVisualPrimaryBrush}", Attribute(target, "FocusVisualPrimaryBrush"));
        Assert.Equal("{TemplateBinding FocusVisualSecondaryBrush}", Attribute(target, "FocusVisualSecondaryBrush"));
        Assert.DoesNotContain(style.Descendants(),
            static element => Attribute(element, "Property") == "UseSystemFocusVisuals");

        var inset = int.Parse(Attribute(margin, "Value")!, CultureInfo.InvariantCulture);
        var outline = int.Parse(Attribute(target, "BorderThickness")!, CultureInfo.InvariantCulture);
        Assert.Equal(outline + 1, inset);
    }

    /// <summary>TabStyles.xaml's DialogueResponseItemStyle.</summary>
    private static XElement Style() =>
        XDocument.Parse(SourceContract.ReadAppSource("TabStyles.xaml")).Descendants()
            .Single(static element => element.Name.LocalName == "Style" &&
                                      (string?)element.Attribute(Xaml + "Key") == "DialogueResponseItemStyle");

    /// <summary>The style's one control template.</summary>
    private static XElement Template(XElement style)
    {
        var template = Assert.Single(style.Descendants(), static element => element.Name.LocalName == "ControlTemplate");
        Assert.Equal("ListViewItem", Attribute(template, "TargetType"));
        return template;
    }

    /// <summary>The visual state whose x:Name is <paramref name="name" />.</summary>
    private static XElement State(XElement template, string name) =>
        template.Descendants().Single(element => element.Name.LocalName == "VisualState" &&
                                                 (string?)element.Attribute(Xaml + "Name") == name);

    /// <summary>The one element under <paramref name="owner" /> whose x:Name is <paramref name="name" />.</summary>
    private static XElement Named(XElement owner, string name) =>
        owner.Descendants().Single(element => (string?)element.Attribute(Xaml + "Name") == name);

    /// <summary>An attribute's value by local name, whatever XML namespace its prefix maps to, or null.</summary>
    private static string? Attribute(XElement element, string localName) =>
        element.Attributes().SingleOrDefault(attribute => attribute.Name.LocalName == localName)?.Value;
}
