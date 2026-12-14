using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     FO3-WEATHER-STRUCTS: the record panel's reflection route asks the Core rule WeatherStructRows (tested in the
///     default suite, WeatherStructRowsTests) before it prints a value as text: TryAddCommonProperty for a field and
///     CreateListItemEntry for a list item. The panel is App code, compiled by no test, so the two call sites and
///     their place before the text fall-through are pinned by source. Near miss: build 41c's files, where neither call
///     exists and a weather struct reached value.ToString(). A weather's Colors go round the common list route, to be
///     named for their game (WEATHER-LABELS-1). Every swatch of a list sits at one place (WEATHER-ALIGN-1).
/// </summary>
public sealed class WeatherStructRowsSourceContractTests
{
    [Fact]
    public void The_panel_asks_WeatherStructRows_before_it_prints_a_value_as_text()
    {
        var formatter = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "EsmView", "PropertyPanel", "EsmPropertyFormatter.cs");
        var itemBuilder = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "EsmView", "PropertyPanel", "EsmItemPropertyBuilder.cs");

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
            "subRow = AddLineGroup(subItemsGrid, sub, subRow, innerBands, callbacks);", "continue;",
            "var rowBand = new Border();", "AddValueOnlySubItem(subItemsGrid, sub, subRow, prop);");

        var nameValue = SourceContract.Extract(panel, "private static void AddNameValueSubItem(",
            "private static void AddSubItemValue(");
        // WEATHER-ALIGN-1 added the widest value of the row's kind to the call (pinned below).
        SourceContract.AssertOrderIgnoringWhitespace(nameValue, "if (sub.Swatch is { } swatch)",
            "AddSwatchedSubItemValue(grid, sub.Value, swatch, sub.WidestValue, row);",
            "AddSubItemValue(grid, sub.Value, row);");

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
            "AddNameValueSubItem(grid, lines[index], row, callbacks);", "return row;");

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
    ///     WEATHER-LABELS-1: a weather's Colors reach the panel through the reflection route (EsmBrowserTreeBuilder.
    ///     BuildProperties), which holds the load's game (allRecords.Game) and the whole list; it hands both to
    ///     EsmItemPropertyBuilder.AddWeatherColors, which asks the Core rule WeatherStructRows.ColorItems (tested in the
    ///     default suite, WeatherColorCategoryNamesTests), before the common list route that sees one item at a time.
    ///     The panel draws a named group's name as a heading line before its lines. Near miss: the base's files, where
    ///     Colors took the common list route and AddLineGroup drew no name.
    /// </summary>
    [Fact]
    public void The_panel_names_a_weather_color_group_by_its_category_for_the_game()
    {
        var treeBuilder = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "EsmView", "EsmBrowserTreeBuilder.cs");
        var buildProperties = SourceContract.Extract(treeBuilder,
            "public static List<EsmPropertyEntry> BuildProperties(", "private static void AddCountAndUse(");
        SourceContract.AssertOrderIgnoringWhitespace(buildProperties,
            "if (record is WeatherRecord && prop.Name == nameof(WeatherRecord.Colors) &&",
            "value is IReadOnlyList<WeatherColor> { Count: > 0 } weatherColors)",
            "EsmItemPropertyBuilder.AddWeatherColors(properties, displayName, prop.Name, weatherColors,",
            "allRecords?.Game ?? BethesdaGame.Unknown, resolver);", "continue;",
            "EsmPropertyFormatter.TryAddCommonProperty(properties, prop, value, displayName, type, resolver);");

        var itemBuilder = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "EsmView", "PropertyPanel", "EsmItemPropertyBuilder.cs");
        SourceContract.AssertOrderIgnoringWhitespace(itemBuilder, "internal static void AddWeatherColors(",
            "WeatherStructRows.ColorItems(colors, game, EsmPropertyFormatter.FormatPropertyName, resolver)");

        var panel = SourceContract.ReadAppSource("PropertyPanelBuilder.cs");
        var group = SourceContract.Extract(panel, "private static int AddLineGroup(",
            "private static void UseBodyText(");
        SourceContract.AssertOrderIgnoringWhitespace(group, "if (!string.IsNullOrEmpty(group.Name))",
            "AddLineGroupHeading(grid, group.Name, row, innerBands);", "var lines = group.SubItems!;",
            "AddNameValueSubItem(grid, lines[index], row, callbacks);", "private static void AddLineGroupHeading(",
            "innerBands.Add(headingBand);", "Style = TextStyle(\"BodyStrongTextBlockStyle\"),",
            "AutomationHeadingLevel.Level4");
    }

    /// <summary>
    ///     WEATHER-ALIGN-1: every swatch of a list sits at one place. The panel hands each swatched line's widest value
    ///     of its kind (EsmPropertyEntry.WidestValue, written by WeatherStructRows and tested in the default suite,
    ///     WeatherSwatchAlignmentTests) to the line, which puts a PropertyWidthStrut holding that text, built by the
    ///     value's own text factory (the same style and padding), in the text's column, before the swatch's column. The
    ///     strut measures its text with unbounded room, asks for PropertyValueSlot.Width of it (tested for real,
    ///     PropertyValueSlotTests) and no height, and never shows its text: transparent, arranged in an empty
    ///     rectangle, no pointer or selection, raw to UI Automation. Layout runs only in a live WinUI tree, so the
    ///     calls are pinned here. Near miss: the base's line, where the column was the value's own width and the swatch
    ///     followed each value's text ("R 2, G 1, B 5, A 0" against "R 102, G 91, B 159, A 0" in the owner's look).
    /// </summary>
    [Fact]
    public void The_panel_holds_each_swatch_at_the_widest_value_of_its_kind()
    {
        var panel = SourceContract.ReadAppSource("PropertyPanelBuilder.cs");
        var swatched = SourceContract.Extract(panel, "private static void AddSwatchedSubItemValue(",
            "private static TextBlock SubItemValueText(");
        SourceContract.AssertOrderIgnoringWhitespace(swatched,
            "private static void AddSwatchedSubItemValue(Grid grid, string value, RgbSwatch swatch, " +
            "string? widestValue, int row)",
            "line.Children.Add(SubItemValueText(value));", "if (!string.IsNullOrEmpty(widestValue))",
            "line.Children.Add(new PropertyWidthStrut(SubItemValueText(widestValue)));",
            "new PropertyColorSwatch(swatch,", "Grid.SetColumn(swatchView, 1);");
        // The strut shares the text's column 0: the columns set are the swatch's (1) and the line's in the list (3).
        Assert.Equal(2, SourceContract.CountOccurrences(swatched, "Grid.SetColumn("));
        SourceContract.AssertContainsIgnoringWhitespace("Grid.SetColumn(line, 3);", swatched);

        var strut = SourceContract.ReadAppSource("PropertyWidthStrut.cs");
        SourceContract.AssertContainsIgnoringWhitespace("internal sealed class PropertyWidthStrut : Panel", strut);
        SourceContract.AssertOrderIgnoringWhitespace(strut, "text.Opacity = 0;", "text.IsHitTestVisible = false;",
            "text.IsTextSelectionEnabled = false;", "text.TextWrapping = TextWrapping.NoWrap;",
            "AutomationProperties.SetAccessibilityView(text, AccessibilityView.Raw);", "IsHitTestVisible = false;",
            "Children.Add(text);");
        var measure = SourceContract.Extract(strut, "protected override Size MeasureOverride(",
            "protected override Size ArrangeOverride(");
        SourceContract.AssertOrderIgnoringWhitespace(measure,
            "_text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));",
            "return new Size(PropertyValueSlot.Width(availableSize.Width, _text.DesiredSize.Width), 0);");
        SourceContract.AssertContainsIgnoringWhitespace("_text.Arrange(new Rect(0, 0, 0, 0));",
            SourceContract.Extract(strut, "protected override Size ArrangeOverride(", "return finalSize;"));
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
