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
    ///     game units reads "About 31 cells, the game's 125,000 units" (the units grouped in the display culture);
    ///     every other number keeps CellsText's "1 cell" and "16 cells". Near misses: the line built from the row's raw
    ///     cells (30.52 cells, the number the owner asked about), the world left out (no game's units could be found),
    ///     the units shown without grouping (125000), and the key typed differently in the code and the catalog.
    /// </summary>
    [Fact]
    public void TheLineUnderEachViewSliderShowsWholeCellsAndTheGamesUnits()
    {
        Assert.True(EnglishResources.All.TryGetValue("Performance_ValueAboutCells", out var about));
        Assert.Equal("About {0} cells, the game's {1} units", about);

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
            "ShowAmount(amount, number, wordKey);");
        Assert.DoesNotContain("CellsText(shown)", row, StringComparison.Ordinal);

        var text = SourceContract.Extract(code, "AmountText(DetailRowAmount amount)", "private static Func<");
        SourceContract.AssertOrderIgnoringWhitespace(text,
            "if (amount.GameUnits is not { } units)",
            "return CellsText(amount.Cells);",
            "catalog.Format(\"Performance_ValueAboutCells\", FormatCells(amount.Cells), " +
            "units.ToString(\"N0\", CultureInfo.CurrentCulture));");
        Assert.Equal(1, SourceContract.CountOccurrences(code, "\"Performance_ValueAboutCells\""));
        Assert.Equal(1, SourceContract.CountOccurrences(code, "DetailCard.Amount("));
    }

    /// <summary>
    ///     Narrator hears the number the line shows: both of a row's controls get their help text formatted with the
    ///     line's number (AmountText of DetailCard.Amount), bound to the catalog so a language switch redraws it, and
    ///     the five help texts with a number begin with that number, not with "{0} cells". Near misses: the help text
    ///     formatted with the row's raw cells (Narrator would say 30.52 cells while the line says about 31), and
    ///     "About 31 cells, the game's 125,000 units cells" from a help text that kept its own "cells".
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
    ///     Both View sliders end at DetailCard.SliderMaximum, the view's limit in whole cells (195, not 195.31), and
    ///     the limit line says the same whole number with the view's exact units: "The view stops at about 195 cells
    ///     (800,000 units)." A Custom picked from the list still saves through DetailCard.ValueOf, which makes it
    ///     whole. Near misses: the old clamp of the raw division left in place (a right end of 195.31), the limit
    ///     line's 195.31 beside the slider's 195, and a Custom rounded in the card instead of in Core (the slider's own
    ///     handler would keep decimals).
    /// </summary>
    [Fact]
    public void TheViewSlidersAndTheLimitLineEndAtWholeCellsAndCustomSavesThroughValueOf()
    {
        Assert.True(EnglishResources.All.TryGetValue("Performance_ViewStops", out var stops));
        Assert.Equal("The view stops at about {0} cells ({1} units).", stops);

        var code = SourceContract.ReadAppSource("PerformanceSettingsCard.xaml.cs");
        var rows = SourceContract.Extract(code, "private void ShowRows(", "private static void ShowRow(");
        SourceContract.AssertOrderIgnoringWhitespace(rows,
            "var maximum = DetailCard.SliderMaximum(world);",
            "DrawDistanceCells.Maximum = LodDistanceCells.Maximum = maximum;",
            "ShowRow(drawDistance,",
            "DetailCard.ViewLimitKey(drawDistance, lodDistance)",
            "RuntimeLocalization.SetText(ViewLimitLine, limitKey, FormatCells((float)maximum),",
            "world.MaxDrawnUnits.ToString(\"N0\", CultureInfo.CurrentCulture));");
        Assert.DoesNotContain("world.MaxDrawnUnits / world.CellSize", code, StringComparison.Ordinal);
        Assert.DoesNotContain("RenderDistanceScale", code, StringComparison.Ordinal);

        var handlers = SourceContract.Extract(code, "private void DistanceChoice_SelectionChanged(",
            "private void SaveRow(");
        Assert.Equal(2, SourceContract.CountOccurrences(handlers, "DetailCard.ValueOf("));
        Assert.DoesNotContain("Math.Round(", handlers, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The two View rows' lines wrap: "About 61 cells, the game's 250,000 units (Not drawn)" is wider than the
    ///     Maps rail. Near miss: a line cut off at the rail's edge.
    /// </summary>
    [Fact]
    public void TheViewRowLinesWrap()
    {
        var markup = SourceContract.ReadAppSource("PerformanceSettingsCard.xaml");
        Assert.Contains(
            "<TextBlock x:Name=\"DrawDistanceAmount\" Grid.Row=\"2\" Grid.ColumnSpan=\"2\" TextWrapping=\"Wrap\" />",
            markup, StringComparison.Ordinal);
        Assert.Contains(
            "<TextBlock x:Name=\"LodDistanceAmount\" Grid.Row=\"2\" Grid.ColumnSpan=\"2\" TextWrapping=\"Wrap\" />",
            markup, StringComparison.Ordinal);
    }
}
