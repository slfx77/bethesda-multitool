using System.Text;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>
///     WEATHER-ALIGN-1, default suite. The owner's look of New Vegas's NVWastelandClearEast (card
///     look-nv-weather-presentation-20261125: "fixed width columns so that all the color squares align horizontally"):
///     each swatch of a weather's Colors sat right after its own value, so "R 2, G 1, B 5, A 0" put its square well
///     left of "R 102, G 91, B 159, A 0"'s. Every line with a swatch now also carries the widest text a value of its
///     kind can have (EsmPropertyEntry.WidestValue), written by the formatter that wrote the value; the panel measures
///     that text to hold the value's column (PropertyWidthStrut, App code, pinned in
///     WeatherStructRowsSourceContractTests; the width rule is PropertyValueSlot, PropertyValueSlotTests). The advance
///     widths below are the panel's faces' in font units (2048 to the em), read from the font files (WEATHER-ALIGN-1's
///     PACKAGE.md for the digits; WEATHER-RGB-1's hex_digit_advances.py for the digits and A to F): Segoe UI Variable,
///     the Body style's face on Windows 11, draws 0 and 2 to 9 1104 wide and 1 776 (at the text optical size 10.5; 1
///     is the narrow one at every size from 5 to 36), A 1321, B 1174, C 1268, D 1436, E 1036 and F 1000 (D the widest
///     up to size 33); Segoe UI, Windows 10's, draws all ten digits 1104 wide and A to F as Segoe UI Variable does at
///     10.5. Since WEATHER-RGB-1 a color is written "RGB(r,g,b) #RRGGBB" (WeatherColorTextTests), so the widest text
///     is "RGB(255,255,255) #DDDDDD": 255 for each decimal channel, D for each hex digit.
/// </summary>
public sealed class WeatherSwatchAlignmentTests
{
    private const string WidestColor = "RGB(255,255,255) #DDDDDD";

    // Advance widths of 0 to 9, then A to F.
    private static readonly int[] SegoeUiVariableAdvances =
        [1104, 776, 1104, 1104, 1104, 1104, 1104, 1104, 1104, 1104, 1321, 1174, 1268, 1436, 1036, 1000];

    private static readonly int[] SegoeUiAdvances =
        [1104, 1104, 1104, 1104, 1104, 1104, 1104, 1104, 1104, 1104, 1321, 1174, 1268, 1436, 1036, 1000];

    // NVWastelandClearEast's Sky-Upper and Fog as the owner's look shows them, Sunrise to Midnight.
    private static readonly WeatherColor ClearEastSkyUpper = new(new WeatherRgba(70, 52, 137, 0),
        new WeatherRgba(102, 91, 159, 0), new WeatherRgba(93, 73, 122, 0), new WeatherRgba(2, 1, 5, 0),
        new WeatherRgba(102, 91, 159, 0), new WeatherRgba(0, 0, 0, 0));

    private static readonly WeatherColor ClearEastFog = new(new WeatherRgba(128, 103, 141, 0),
        new WeatherRgba(128, 103, 141, 0), new WeatherRgba(128, 103, 141, 0), new WeatherRgba(13, 11, 17, 0),
        new WeatherRgba(128, 103, 141, 0), new WeatherRgba(0, 0, 0, 0));

    /// <summary>
    ///     Every line of a weather's Colors carries "RGB(255,255,255) #DDDDDD": its own text with every decimal number
    ///     at 255 and every hex digit D, so the text the panel measures has the value's notation and separators. Near
    ///     miss, the swatch right after each value's own text (WEATHER-ALIGN-1's base): each value's own text in this
    ///     notation is seven different widths in Segoe UI Variable across the look's twelve lines.
    /// </summary>
    [Fact]
    public void Every_line_of_a_weathers_colors_carries_the_widest_color_value()
    {
        var items = WeatherStructRows.ColorItems([ClearEastSkyUpper, ClearEastFog], BethesdaGame.FalloutNewVegas,
            WeatherStructRowsTests.Label, null);

        var lines = items.SelectMany(item => item.SubItems!).ToList();

        Assert.Equal(12, lines.Count);
        Assert.All(lines, line => Assert.NotNull(line.Swatch));
        Assert.All(lines, line => Assert.Equal(WidestColor, line.WidestValue));
        Assert.All(lines, line => Assert.Equal(line.WidestValue, AtWidest(line.Value)));
        Assert.Equal(7, lines.Select(line => NumberWidth(line.Value, SegoeUiVariableAdvances)).Distinct().Count());
        Assert.All(items, item => Assert.Null(item.WidestValue));
    }

    /// <summary>
    ///     The other swatched rows carry the same widest value: a Cloud Colors item's lines, Skyrim's glare rows and
    ///     DATA's Lightning Color (three stored bytes), all written in the one notation since WEATHER-RGB-1.
    ///     Directional Ambient, whose bands are built as color members and then lose their swatch (the model's mean),
    ///     loses its widest value with it; DATA's other members carry none. Near miss: WEATHER-ALIGN-1's two kinds, the
    ///     lightning color's "RGB(255,255,255)" beside the others' "RGBA(255,255,255,255)".
    /// </summary>
    [Fact]
    public void Every_other_swatched_row_carries_the_same_widest_value()
    {
        byte[] stored = [10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110, 2, 1, 2, 3];
        var data = MiscEnvironmentHandler.ReadWeatherData(stored, BethesdaGame.Oblivion);
        var weather = new WeatherRecord
        {
            FormId = 0x400,
            DirectionalAmbient = ClearEastSkyUpper,
            SunGlareColor = ClearEastFog
        };

        var cloudColor = WeatherStructRows.ItemRow(ClearEastSkyUpper, WeatherStructRowsTests.Label, null);
        var dataRow = WeatherStructRows.Row("Data", "General", data, WeatherStructRowsTests.Label, null);
        var rows = WeatherStructRowsTests.ReflectionRoute(weather, null);

        Assert.NotNull(cloudColor);
        Assert.All(cloudColor.SubItems!, line => Assert.Equal(WidestColor, line.WidestValue));
        Assert.All(Assert.Single(rows, row => row.Name == "Sun Glare Color").SubItems!,
            line => Assert.Equal(WidestColor, line.WidestValue));
        Assert.NotNull(dataRow);
        var lightning = Assert.Single(dataRow.SubItems!, line => line.WidestValue is not null);
        Assert.Equal("Lightning Color", lightning.Name);
        Assert.Equal("RGB(1,2,3) #010203", lightning.Value);
        Assert.Equal(WidestColor, lightning.WidestValue);
        Assert.All(Assert.Single(rows, row => row.Name == "Directional Ambient").SubItems!,
            line => Assert.Null(line.WidestValue));
    }

    /// <summary>
    ///     A color is written "RGB(r,g,b) #RRGGBB" whatever the panel's labels are: the labels name the rows, not the
    ///     channels. Near miss: the earlier "R 70, G 52, B 137, A 0", whose channel letters came from the labels and
    ///     became "Red 70, Green 52, ..." with longer ones.
    /// </summary>
    [Fact]
    public void A_color_is_written_in_one_notation_whatever_the_labels()
    {
        byte[] stored = [10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110, 2, 1, 2, 3];
        var data = MiscEnvironmentHandler.ReadWeatherData(stored, BethesdaGame.Oblivion);

        var item = WeatherStructRows.ItemRow(ClearEastSkyUpper, LongLabel, null);
        var dataRow = WeatherStructRows.Row("Data", "General", data, LongLabel, null);

        Assert.NotNull(item);
        Assert.Equal("RGB(70,52,137) #463489", item.SubItems![0].Value);
        Assert.All(item.SubItems!, line => Assert.Equal(WidestColor, line.WidestValue));
        Assert.NotNull(dataRow);
        var lightning = Assert.Single(dataRow.SubItems!, line => line.WidestValue is not null);
        Assert.Equal("RGB(1,2,3) #010203", lightning.Value);
        Assert.Equal(WidestColor, lightning.WidestValue);
    }

    /// <summary>
    ///     No color's text is wider than the widest value in the panel's faces: for every value 0 to 255 in every
    ///     channel (a channel's decimal and hex digits depend on that channel alone), each line's value is the widest
    ///     value's shape (the same notation and separators) and its digits are no wider. Near misses: 255's own hex,
    ///     "#FFFFFF", is narrower than "#DDDDDD" in both faces (F is the narrowest of A to F), as is "#AAAAAA" (A is
    ///     the next widest); and a widest value written with the most decimal digits but with 1s ("RGB(111,...") is
    ///     narrower than one such as 200's in Segoe UI Variable, whose 1 is narrow; in Segoe UI it would pass, so the
    ///     measured faces matter.
    /// </summary>
    [Fact]
    public void No_color_is_wider_than_the_widest_value_in_the_panels_faces()
    {
        for (var value = 0; value <= byte.MaxValue; value++)
        {
            var rgba = new WeatherRgba((byte)value, (byte)value, (byte)value, (byte)value);
            var item = WeatherStructRows.ItemRow(new WeatherColor(rgba, rgba, rgba, rgba), WeatherStructRowsTests.Label,
                null);

            Assert.NotNull(item);
            foreach (var line in item.SubItems!)
            {
                Assert.Equal(line.WidestValue, AtWidest(line.Value));
                Assert.True(NumberWidth(line.Value, SegoeUiVariableAdvances) <=
                    NumberWidth(line.WidestValue!, SegoeUiVariableAdvances), line.Value);
                Assert.True(NumberWidth(line.Value, SegoeUiAdvances) <= NumberWidth(line.WidestValue!, SegoeUiAdvances),
                    line.Value);
            }
        }

        foreach (var advances in new[] { SegoeUiVariableAdvances, SegoeUiAdvances })
        {
            Assert.True(NumberWidth("RGB(255,255,255) #FFFFFF", advances) < NumberWidth(WidestColor, advances));
            Assert.True(NumberWidth("RGB(255,255,255) #AAAAAA", advances) < NumberWidth(WidestColor, advances));
        }

        const string ones = "RGB(111,111,111) #DDDDDD";
        const string twoHundreds = "RGB(200,200,200) #DDDDDD";
        Assert.True(NumberWidth(ones, SegoeUiVariableAdvances) < NumberWidth(twoHundreds, SegoeUiVariableAdvances));
        Assert.Equal(NumberWidth(ones, SegoeUiAdvances), NumberWidth(twoHundreds, SegoeUiAdvances));
        Assert.Equal(NumberWidth(WidestColor, SegoeUiVariableAdvances),
            NumberWidth(twoHundreds, SegoeUiVariableAdvances));
    }

    /// <summary>The panel's copy of a row (PanelRowRules) keeps the widest value; a new entry has none.</summary>
    [Fact]
    public void A_copied_entry_keeps_its_widest_value()
    {
        var source = new EsmPropertyEntry
        {
            Name = "Day",
            Value = "RGB(1,2,3) #010203",
            Swatch = new RgbSwatch(1, 2, 3),
            WidestValue = WidestColor
        };

        Assert.Equal(WidestColor, new EsmPropertyEntry(source).WidestValue);
        Assert.Null(new EsmPropertyEntry(new EsmPropertyEntry()).WidestValue);
    }

    // The panel's labels with each channel's name written out: longer than its one letter, as a translation might be.
    // The color text ignores them.
    private static string LongLabel(string name)
    {
        return name switch
        {
            "R" => "Red",
            "G" => "Green",
            "B" => "Blue",
            "A" => "Alpha",
            _ => WeatherStructRowsTests.Label(name)
        };
    }

    // The color text at its widest: every run of decimal digits before the " #" written 255, every hex digit after it
    // written D.
    private static string AtWidest(string text)
    {
        var hash = text.IndexOf(" #", StringComparison.Ordinal);
        Assert.True(hash > 0, text);
        var result = new StringBuilder(text.Length);
        for (var index = 0; index < hash; index++)
        {
            if (!char.IsAsciiDigit(text[index]))
            {
                result.Append(text[index]);
            }
            else if (!char.IsAsciiDigit(text[index - 1]))
            {
                result.Append("255");
            }
        }

        result.Append(" #");
        result.Append('D', text.Length - hash - 2);
        return result.ToString();
    }

    // The advance widths of the text's numbers in a face: the decimal digits before the " #" and the hex digits after
    // it. Two texts of the same shape (the same characters between their numbers) differ in width only by these.
    private static int NumberWidth(string text, int[] advances)
    {
        var hash = text.IndexOf(" #", StringComparison.Ordinal);
        var decimals = text[..hash].Where(char.IsAsciiDigit).Sum(digit => advances[digit - '0']);
        var hex = text[(hash + 2)..].Sum(digit => advances[char.IsAsciiDigit(digit) ? digit - '0' : digit - 'A' + 10]);
        return decimals + hex;
    }
}
