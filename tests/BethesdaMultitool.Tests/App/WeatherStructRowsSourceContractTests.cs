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
            "internal static EsmPropertyEntry CreateListItemEntry(", "WeatherStructRows.ItemText(", ".GetType()");
    }
}
