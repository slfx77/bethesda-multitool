using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     FO3-WEATHER-STRUCTS: the record panel's reflection route asks the Core rule WeatherStructRows (tested in the
///     default suite, WeatherStructRowsTests) before it prints a value as text: TryAddCommonProperty for a field and
///     CreateListItemEntry for a list item. The panel is App code, compiled by no test, so the two call sites and
///     their place before the text fall-through are pinned by source. Near miss: build 41c's files, where neither call
///     exists and a weather struct reached value.ToString().
/// </summary>
public sealed class WeatherStructRowsSourceContractTests
{
    [Fact]
    public void The_panel_asks_WeatherStructRows_before_it_prints_a_value_as_text()
    {
        var formatter = SourceContract.ReadAppSource("EsmPropertyFormatter.cs");
        var itemBuilder = SourceContract.ReadAppSource("EsmItemPropertyBuilder.cs");

        // Only the calls and their place before the text fall-through: argument lists and statements may change.
        SourceContract.AssertOrderIgnoringWhitespace(formatter,
            "internal static bool TryAddCommonProperty(", "WeatherStructRows.Row(", "FormatPropertyValue(");
        SourceContract.AssertOrderIgnoringWhitespace(itemBuilder,
            "internal static EsmPropertyEntry CreateListItemEntry(", "WeatherStructRows.ItemRow(", ".GetType()");
    }

    /// <summary>
    ///     WEATHER-PRES-1: the panel draws a line group (EsmPropertyEntry.IsLineGroup, WeatherStructRows.ItemRow) as
    ///     one banded row per line, before the one-row branches, and a value with a swatch (EsmPropertyEntry.Swatch) as
    ///     its text and then the swatch, named by RgbSwatch.AccessibleNameKey. The panel is built in code, so the XAML
    ///     accessibility ratchets do not see it: the name is pinned here. Near miss: HEAD's panel, where a line group
    ///     would fall to the value-only branch (an empty line) and no value has a swatch.
    /// </summary>
    [Fact]
    public void The_panel_draws_line_groups_and_named_swatches()
    {
        var panel = SourceContract.ReadAppSource("PropertyPanelBuilder.cs");

        var subItems = SourceContract.Extract(panel, "private static Grid BuildSubItemsGrid(",
            "private static void AddMultiColumnSubItem(");
        SourceContract.AssertOrderIgnoringWhitespace(subItems, "if (IsValueOnlyCode(sub))",
            "if (sub.IsLineGroup && sub.SubItems is { Count: > 0 })",
            "subRow = AddLineGroup(subItemsGrid, sub, subRow, innerBands);", "continue;",
            "var rowBand = new Border();", "AddValueOnlySubItem(subItemsGrid, sub, subRow, prop);");

        var nameValue = SourceContract.Extract(panel, "private static void AddNameValueSubItem(",
            "private static void AddSubItemValue(");
        SourceContract.AssertOrderIgnoringWhitespace(nameValue, "if (sub.Swatch is { } swatch)",
            "AddSwatchedSubItemValue(grid, sub.Value, swatch, row);", "AddSubItemValue(grid, sub.Value, row);");

        var swatched = SourceContract.Extract(panel, "private static void AddSwatchedSubItemValue(",
            "private static TextBlock SubItemValueText(");
        // A grid of two columns (*, Auto), not a horizontal StackPanel, so the text still wraps.
        SourceContract.AssertOrderIgnoringWhitespace(swatched,
            "var line = new Grid { HorizontalAlignment = HorizontalAlignment.Left };",
            "new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }",
            "new ColumnDefinition { Width = GridLength.Auto }",
            "line.Children.Add(SubItemValueText(value));",
            "new PropertyColorSwatch(swatch,",
            "Strings.GetFormat(RgbSwatch.AccessibleNameKey, swatch.R, swatch.G, swatch.B)",
            "Grid.SetColumn(swatchView, 1);");
        Assert.DoesNotContain("StackPanel", swatched, StringComparison.Ordinal);

        var group = SourceContract.Extract(panel, "private static int AddLineGroup(",
            "private static void UseBodyText(");
        SourceContract.AssertOrderIgnoringWhitespace(group, "innerBands.Add(band);",
            "AddNameValueSubItem(grid, lines[index], row);", "return row;");

        var swatch = SourceContract.ReadAppSource("PropertyColorSwatch.cs");
        SourceContract.AssertContainsIgnoringWhitespace("AutomationProperties.SetName(this, accessibleName);", swatch);
        SourceContract.AssertContainsIgnoringWhitespace(
            "protected override AutomationPeer OnCreateAutomationPeer() => " +
            "new PropertyColorSwatchAutomationPeer(this);", swatch);
        SourceContract.AssertContainsIgnoringWhitespace("AutomationControlType.Image", swatch);
        // The stored bytes, opaque: no conversion between the record and the brush.
        SourceContract.AssertContainsIgnoringWhitespace(
            "Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, color.R, color.G, color.B))", swatch);
        // The two-tone edge: black outside, white inside (the outer ring on the Grid, the inner on its Border).
        SourceContract.AssertOrderIgnoringWhitespace(swatch, "private const byte OuterRing = 0;",
            "private const byte InnerRing = 255;",
            "BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, OuterRing, OuterRing, OuterRing));",
            "Children.Add(new Border",
            "BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, InnerRing, InnerRing, InnerRing)),");
    }

    /// <summary>
    ///     The swatch's accessible name is a catalog text with the three numbers in order. Near miss: a key the
    ///     catalog lacks, which the localization layer would show as the key itself.
    /// </summary>
    [Fact]
    public void The_swatch_name_is_in_the_catalog_with_red_green_and_blue()
    {
        var resources = SourceContract.ReadSource("src", "BethesdaMultitool", "Strings", "en-US", "Resources.resw");
        var start = "<data name=\"" + RgbSwatch.AccessibleNameKey + "\" xml:space=\"preserve\"><value>";

        var value = SourceContract.Extract(resources, start, "</value>")[start.Length..];

        Assert.Equal("Color swatch, red {0}, green {1}, blue {2}", value);
    }
}
