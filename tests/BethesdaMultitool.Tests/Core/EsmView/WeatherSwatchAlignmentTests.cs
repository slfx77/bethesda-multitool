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
///     WeatherStructRowsSourceContractTests; the width rule is PropertyValueSlot, PropertyValueSlotTests). The digit
///     widths below are the panel's faces' advance widths in font units (2048 to the em), read from the font files
///     (WEATHER-ALIGN-1's PACKAGE.md): Segoe UI Variable, the Body style's face on Windows 11, draws 0 and 2 to 9 1104
///     wide and 1 776 (at the text optical size 10.5; 1 is the narrow one at every size from 5 to 36); Segoe UI,
///     Windows 10's, draws all ten 1104 wide.
/// </summary>
public sealed class WeatherSwatchAlignmentTests
{
    private const string WidestRgba = "RGBA(255,255,255,255)";
    private const string WidestRgb = "RGB(255,255,255)";

    private static readonly int[] SegoeUiVariableDigits = [1104, 776, 1104, 1104, 1104, 1104, 1104, 1104, 1104, 1104];

    private static readonly int[] SegoeUiDigits = [1104, 1104, 1104, 1104, 1104, 1104, 1104, 1104, 1104, 1104];

    // NVWastelandClearEast's Sky-Upper and Fog as the owner's look shows them, Sunrise to Midnight.
    private static readonly WeatherColor ClearEastSkyUpper = new(new WeatherRgba(70, 52, 137, 0),
        new WeatherRgba(102, 91, 159, 0), new WeatherRgba(93, 73, 122, 0), new WeatherRgba(2, 1, 5, 0),
        new WeatherRgba(102, 91, 159, 0), new WeatherRgba(0, 0, 0, 0));

    private static readonly WeatherColor ClearEastFog = new(new WeatherRgba(128, 103, 141, 0),
        new WeatherRgba(128, 103, 141, 0), new WeatherRgba(128, 103, 141, 0), new WeatherRgba(13, 11, 17, 0),
        new WeatherRgba(128, 103, 141, 0), new WeatherRgba(0, 0, 0, 0));

    /// <summary>
    ///     Every line of a weather's Colors carries "RGBA(255,255,255,255)": its own text with every number at
    ///     255, so the text the panel measures has the value's notation and separators. Near miss, the base: the swatch
    ///     followed each value's own text, which in the look's twelve lines is six different widths in Segoe UI
    ///     Variable.
    /// </summary>
    [Fact]
    public void Every_line_of_a_weathers_colors_carries_the_widest_rgba_value()
    {
        var items = WeatherStructRows.ColorItems([ClearEastSkyUpper, ClearEastFog], BethesdaGame.FalloutNewVegas,
            WeatherStructRowsTests.Label, null);

        var lines = items.SelectMany(item => item.SubItems!).ToList();

        Assert.Equal(12, lines.Count);
        Assert.All(lines, line => Assert.NotNull(line.Swatch));
        Assert.All(lines, line => Assert.Equal(WidestRgba, line.WidestValue));
        Assert.All(lines, line => Assert.Equal(line.WidestValue, EveryNumberAt255(line.Value)));
        Assert.Equal(6, lines.Select(line => DigitWidth(line.Value, SegoeUiVariableDigits)).Distinct().Count());
        Assert.All(items, item => Assert.Null(item.WidestValue));
    }

    /// <summary>
    ///     The other swatched rows carry the widest value of their own kind: a Cloud Colors item's lines and Skyrim's
    ///     glare rows the RGBA one, DATA's Lightning Color (three stored bytes) the RGB one. Directional Ambient, whose
    ///     bands are built as color members and then lose their swatch (the model's mean), loses its widest value with
    ///     it; DATA's other members carry none. Near miss: one RGBA width for every swatched row, which would leave a
    ///     gap of "A" and ",255" between the lightning color's text and its swatch.
    /// </summary>
    [Fact]
    public void Every_other_swatched_row_carries_the_widest_value_of_its_kind()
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
        Assert.All(cloudColor.SubItems!, line => Assert.Equal(WidestRgba, line.WidestValue));
        Assert.All(Assert.Single(rows, row => row.Name == "Sun Glare Color").SubItems!,
            line => Assert.Equal(WidestRgba, line.WidestValue));
        Assert.NotNull(dataRow);
        var lightning = Assert.Single(dataRow.SubItems!, line => line.WidestValue is not null);
        Assert.Equal("Lightning Color", lightning.Name);
        Assert.Equal("RGB(1,2,3)", lightning.Value);
        Assert.Equal(WidestRgb, lightning.WidestValue);
        Assert.All(Assert.Single(rows, row => row.Name == "Directional Ambient").SubItems!,
            line => Assert.Null(line.WidestValue));
    }

    /// <summary>
    ///     A color is written RGBA(r,g,b,a), or RGB(r,g,b) without alpha, as the owner asked on card
    ///     look-nv-weather-alignment-20261125 ("displayed as e.g., RGBA(255,255,255,255)"), whatever the panel's labels
    ///     are: the labels name the rows, not the channels. Near miss: the earlier "R 70, G 52, B 137, A 0", whose
    ///     channel letters came from the labels and became "Red 70, Green 52, ..." with longer ones.
    /// </summary>
    [Fact]
    public void A_color_is_written_in_rgba_notation_whatever_the_labels()
    {
        byte[] stored = [10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110, 2, 1, 2, 3];
        var data = MiscEnvironmentHandler.ReadWeatherData(stored, BethesdaGame.Oblivion);

        var item = WeatherStructRows.ItemRow(ClearEastSkyUpper, LongLabel, null);
        var dataRow = WeatherStructRows.Row("Data", "General", data, LongLabel, null);

        Assert.NotNull(item);
        Assert.Equal("RGBA(70,52,137,0)", item.SubItems![0].Value);
        Assert.All(item.SubItems!, line => Assert.Equal(WidestRgba, line.WidestValue));
        Assert.NotNull(dataRow);
        var lightning = Assert.Single(dataRow.SubItems!, line => line.WidestValue is not null);
        Assert.Equal("RGB(1,2,3)", lightning.Value);
        Assert.Equal(WidestRgb, lightning.WidestValue);
    }

    /// <summary>
    ///     No byte's text is wider than 255's in the panel's faces: for every value 0 to 255 in every channel, each
    ///     line's value is the widest value's shape (the same notation and separators) and its digits are no wider.
    ///     Near miss: a widest value written with the most digits but with 1s ("RGBA(111,...") is narrower than a value
    ///     such as 200's in Segoe UI Variable, whose 1 is narrow; in Segoe UI it would pass, so the measured faces
    ///     matter.
    /// </summary>
    [Fact]
    public void No_byte_is_wider_than_255_in_the_panels_faces()
    {
        for (var value = 0; value <= byte.MaxValue; value++)
        {
            var rgba = new WeatherRgba((byte)value, (byte)value, (byte)value, (byte)value);
            var item = WeatherStructRows.ItemRow(new WeatherColor(rgba, rgba, rgba, rgba), WeatherStructRowsTests.Label,
                null);

            Assert.NotNull(item);
            foreach (var line in item.SubItems!)
            {
                Assert.Equal(line.WidestValue, EveryNumberAt255(line.Value));
                Assert.True(DigitWidth(line.Value, SegoeUiVariableDigits) <=
                    DigitWidth(line.WidestValue!, SegoeUiVariableDigits), line.Value);
                Assert.True(DigitWidth(line.Value, SegoeUiDigits) <= DigitWidth(line.WidestValue!, SegoeUiDigits),
                    line.Value);
            }
        }

        const string ones = "RGBA(111,111,111,111)";
        const string twoHundreds = "RGBA(200,200,200,200)";
        Assert.True(DigitWidth(ones, SegoeUiVariableDigits) < DigitWidth(twoHundreds, SegoeUiVariableDigits));
        Assert.Equal(DigitWidth(ones, SegoeUiDigits), DigitWidth(twoHundreds, SegoeUiDigits));
        Assert.Equal(DigitWidth(WidestRgba, SegoeUiVariableDigits), DigitWidth(twoHundreds, SegoeUiVariableDigits));
    }

    /// <summary>The panel's copy of a row (PanelRowRules) keeps the widest value; a new entry has none.</summary>
    [Fact]
    public void A_copied_entry_keeps_its_widest_value()
    {
        var source = new EsmPropertyEntry
        {
            Name = "Day",
            Value = "RGBA(1,2,3,0)",
            Swatch = new RgbSwatch(1, 2, 3),
            WidestValue = WidestRgba
        };

        Assert.Equal(WidestRgba, new EsmPropertyEntry(source).WidestValue);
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

    // The text with every run of digits written 255.
    private static string EveryNumberAt255(string text)
    {
        var result = new StringBuilder(text.Length);
        for (var index = 0; index < text.Length; index++)
        {
            if (!char.IsAsciiDigit(text[index]))
            {
                result.Append(text[index]);
            }
            else if (index == 0 || !char.IsAsciiDigit(text[index - 1]))
            {
                result.Append("255");
            }
        }

        return result.ToString();
    }

    // The advance widths of the text's digits in a face: two texts of the same shape (the same characters between
    // their numbers) differ in width only by these.
    private static int DigitWidth(string text, int[] digits)
    {
        return text.Where(char.IsAsciiDigit).Sum(digit => digits[digit - '0']);
    }
}
