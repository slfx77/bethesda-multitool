using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The Performance card's View rows in whole cells (owner, review page, December 8: "why are the LOD and draw
///     distance not an integer amount of cells?"). The decisions are tested headless: Amount, SliderMaximum and
///     ValueOf's whole Custom in DetailCardTests, and the whole-cell Page Up and Page Down in WindowDetailViewTests.
///     These facts read source text, the repo's last resort, because the card's code-behind is App code that is not
///     compiled into the test project. They prove only that the card shows those decisions: the line under each slider
///     and its Narrator help text from DetailCard.Amount, the game's units in the catalog's words (read for real from
///     the English catalog), the sliders' right end and the view's limit line from DetailCard.SliderMaximum, and the
///     lines wrapping in the narrow rail.
/// </summary>
public sealed class PerformanceWholeCellsSourceContractTests
{
    /// <summary>
    ///     The line under a View row's slider comes from DetailCard.Amount with the row's world, and a game's value in
    ///     game units puts them first, followed by the cell equivalent to one decimal. Cell-based distances use the
    ///     regular singular or plural cell caption.
    /// </summary>
    [Fact]
    public void TheLineUnderEachViewSliderShowsTheGamesUnitsAndCellEquivalent()
    {
        Assert.True(EnglishResources.All.TryGetValue("Performance_Units", out var units));
        Assert.Equal("{0} units", units);
        Assert.Equal(" · {0}", EnglishResources.All["Performance_WordAfterValue"]);
        Assert.True(EnglishResources.All.TryGetValue("Performance_ValueWholeCells", out var whole));
        Assert.Equal("{0} units ({1})", whole);

        var code = SourceContract.ReadAppSource("PerformanceSettingsCard.xaml.cs");
        var rows = SourceContract.Extract(code, "private void ShowRows(", "private static void ShowRow(");
        SourceContract.AssertOrderIgnoringWhitespace(rows,
            "ShowRow(drawDistance, world, DrawDistanceChoice,",
            "ShowRow(lodDistance, world, LodDistanceChoice,");

        var row = SourceContract.Extract(code, "private static void ShowRow(", "private static void ShowEnds(");
        SourceContract.AssertOrderIgnoringWhitespace(row,
            "private static void ShowRow(DetailCardRow row, DetailWorld? world,",
            "var wordKey = row.Word == DetailRowWord.Changed ? null : DetailCard.WordKey(row.Word);",
            "var number = DetailCard.Amount(row, world) is { } shown ? AmountText(shown) : null;",
            "ShowAmount(amount, word, number, wordKey);");
        Assert.DoesNotContain("CellsText(shown)", row, StringComparison.Ordinal);

        var text = SourceContract.Extract(code, "AmountText(DetailRowAmount amount)", "private static Func<");
        SourceContract.AssertOrderIgnoringWhitespace(text,
            "if (amount.GameUnits is not { } units)",
            "return CellsText(amount.Cells);",
            "var cells = CellsText(MathF.Round(amount.Cells, 1, MidpointRounding.AwayFromZero));",
            "catalog.Format(\"Performance_ValueWholeCells\", units.ToString(\"N0\", catalog.Culture), cells(catalog));");
        Assert.Contains("DetailCard.UsesGameUnits(row.Row, world) ? world!.CellSize : null", row, StringComparison.Ordinal);
        Assert.Contains("(slider.Minimum * size).ToString(\"N0\", CultureInfo.CurrentCulture)", code, StringComparison.Ordinal);
        Assert.Contains("(slider.Maximum * size).ToString(\"N0\", CultureInfo.CurrentCulture)", code, StringComparison.Ordinal);
        Assert.Equal(1, SourceContract.CountOccurrences(code, "DetailCard.Amount("));
    }

    /// <summary>
    ///     Narrator hears the number the line shows: both of a row's controls get their help text formatted with the
    ///     line's number (AmountText of DetailCard.Amount), bound to the catalog so a language switch redraws it, and
    ///     the five help texts with a number begin with that number, not with "{0} cells". Near misses: the help text
    ///     formatted with the row's raw cells (Narrator would say 30.52 cells while the line says about 31), and
    ///     "125000 units (about 31 cells) cells" from a help text that kept its own "cells".
    /// </summary>
    [Fact]
    public void TheHelpTextSaysTheLinesNumber()
    {
        string[] numberHelpKeys =
        [
            "Performance_HelpNotDrawn",
            "Performance_HelpChanged",
            "Performance_HelpFullModels",
            "Performance_HelpOurs",
            "Performance_HelpGameValue"
        ];
        foreach (var key in numberHelpKeys)
        {
            Assert.True(EnglishResources.All.TryGetValue(key, out var english), key);
            Assert.StartsWith("{0}", english, StringComparison.Ordinal);
            Assert.DoesNotContain("{0} cells", english, StringComparison.Ordinal);
        }

        var code = SourceContract.ReadAppSource("PerformanceSettingsCard.xaml.cs");
        var row = SourceContract.Extract(code, "private static void ShowRow(", "private static void ShowEnds(");
        SourceContract.AssertOrderIgnoringWhitespace(row,
            "var number = DetailCard.Amount(row, world) is { } shown ? AmountText(shown) : null;",
            "ShowHelp(choice, row, number);",
            "ShowHelp(cells, row, number);");

        var showHelp = SourceContract.Extract(code, "private static void ShowHelp(",
            "private static string FormatCells(");
        SourceContract.AssertOrderIgnoringWhitespace(showHelp,
            "Func<Slfx77.Multitool.Core.Localization.IStringCatalog, string>? number)",
            "DetailCard.HelpKey(row.Row, row.Choice, row.Word, row.Cells)",
            "if (number is not null)",
            "RuntimeLocalization.Bind(control, AutomationProperties.HelpTextProperty,",
            "catalog => catalog.Format(key, number(catalog)));",
            "RuntimeLocalization.Set(control, AutomationProperties.HelpTextProperty, key);");
        Assert.DoesNotContain("FormatCells(", showHelp, StringComparison.Ordinal);
        Assert.DoesNotContain("row.Cells is { }", showHelp, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Both View sliders end at DetailCard.SliderMaximum, the last whole cell step (195). The limit caption
    ///     gives the exact 800,000 units and their 195.3-cell equivalent. Custom still saves through DetailCard.ValueOf.
    /// </summary>
    [Fact]
    public void TheViewSlidersAndTheLimitLineEndAtWholeCellsAndCustomSavesThroughValueOf()
    {
        Assert.True(EnglishResources.All.TryGetValue("Performance_ViewStops", out var stops));
        Assert.Equal("The view stops at {0} units ({1} cells).", stops);

        var code = SourceContract.ReadAppSource("PerformanceSettingsCard.xaml.cs");
        var rows = SourceContract.Extract(code, "private void ShowRows(", "private static void ShowRow(");
        SourceContract.AssertOrderIgnoringWhitespace(rows,
            "var maximum = DetailCard.SliderMaximum(world);",
            "DrawDistanceCells.Maximum = LodDistanceCells.Maximum = maximum;",
            "ShowRow(drawDistance,",
            "DetailCard.ViewLimitKey(drawDistance, lodDistance)",
            "RuntimeLocalization.SetText(ViewLimitLine, limitKey,",
            "world.MaxDrawnUnits.ToString(\"N0\", CultureInfo.CurrentCulture),",
            "FormatCells(MathF.Round(world.MaxDrawnUnits / world.CellSize, 1, MidpointRounding.AwayFromZero)));" );
        Assert.Equal(1, SourceContract.CountOccurrences(code, "world.MaxDrawnUnits / world.CellSize"));
        Assert.DoesNotContain("RenderDistanceScale", code, StringComparison.Ordinal);

        var handlers = SourceContract.Extract(code, "private void DistanceChoice_SelectionChanged(",
            "private void SaveRow(");
        Assert.Equal(2, SourceContract.CountOccurrences(handlers, "DetailCard.ValueOf("));
        Assert.DoesNotContain("Math.Round(", handlers, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The two View rows' lines wrap: "250000 units (about 61 cells) (Not drawn)" is wider than the
    ///     Maps rail. Near miss: a line cut off at the rail's edge.
    /// </summary>
    [Fact]
    public void TheViewRowLinesWrap()
    {
        var markup = SourceContract.ReadAppSource("PerformanceSettingsCard.xaml");
        Assert.Contains(
            "<ctk:WrapPanel x:Name=\"DrawDistanceAmount\" Grid.Row=\"2\" Grid.ColumnSpan=\"2\" Orientation=\"Horizontal\">",
            markup, StringComparison.Ordinal);
        Assert.Contains(
            "<ctk:WrapPanel x:Name=\"LodDistanceAmount\" Grid.Row=\"2\" Grid.ColumnSpan=\"2\" Orientation=\"Horizontal\">",
            markup, StringComparison.Ordinal);
        Assert.Contains("<TextBlock x:Name=\"DrawDistanceValue\" TextWrapping=\"Wrap\"", markup, StringComparison.Ordinal);
        Assert.Contains("<TextBlock x:Name=\"LodDistanceValue\" TextWrapping=\"Wrap\"", markup, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"DrawDistanceWord\" Foreground=\"{ThemeResource TextFillColorSecondaryBrush}\" TextWrapping=\"Wrap\"", markup, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"LodDistanceWord\" Foreground=\"{ThemeResource TextFillColorSecondaryBrush}\" TextWrapping=\"Wrap\"", markup, StringComparison.Ordinal);
        var code = SourceContract.ReadAppSource("PerformanceSettingsCard.xaml.cs");
        Assert.Contains("ShowAmount(amount, word, AmountText(new DetailRowAmount(value.Number, units)), null);", code, StringComparison.Ordinal);
        Assert.Contains("RuntimeLocalization.Bind(amount, TextBlock.TextProperty,", code, StringComparison.Ordinal);
        Assert.Contains("RuntimeLocalization.Bind(word, TextBlock.TextProperty,", code, StringComparison.Ordinal);
    }
}
