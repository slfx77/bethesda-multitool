using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>
///     WEATHER-RGB-1, default suite. The owner asked of the Records panel's weather colors, then written
///     "RGBA(r,g,b,a)": "What does the actual editor take as input? Is this easy for copy and pasting? Is alpha ever
///     not 0? Would hex be better?" The editors' own dialog resources answer the first (New Vegas's Geck.exe dialog 311
///     and the Skyrim and Fallout 4 CreationKit.exe weather pages: an R, a G and a B box that take digits only
///     (ES_NUMBER) and a Select Color button, no alpha box and no hex box; the programs import the Windows color
///     dialog, ChooseColor, which takes decimal red, green and blue or hue, saturation and luminosity, and which that
///     button most likely opens); xEdit names the fourth byte Unused and writes "RGB(r, g, b)"; and the installed
///     masters store 0 there in every Oblivion, Fallout 3 and New Vegas color (WEATHER-RGB-1's
///     survey_weather_alpha.py). A color is now written "#RRGGBB RGB(r,g,b)" (WeatherStructRows.ColorText): the
///     bytes for a color picker's one # box, then the three numbers to type into the editors' boxes. The decimal came
///     first until the owner asked on December 14: "Can we put the hex first followed by the RGB?" Near miss for
///     every test: that order, and the first notation's "RGBA(r,g,b,a)", whose fourth number no editor takes and which CSS reads as an alpha, 0
///     being fully transparent.
/// </summary>
public sealed class WeatherColorTextTests
{
    private static readonly string[] SunGlareLines =
    [
        "Sunrise|#FFFFFF RGB(255,255,255)", "Day|#FFFFFF RGB(255,255,255)", "Sunset|#FFFFFF RGB(255,255,255)",
        "Night|#FFFFFF RGB(255,255,255)"
    ];

    /// <summary>
    ///     The text is the red, green and blue as six uppercase hex digits, then the same three bytes in decimal, for
    ///     every value of every channel: each part pastes as the color the swatch shows.
    /// </summary>
    [Fact]
    public void The_text_is_the_hex_then_the_decimal_of_the_same_three_bytes()
    {
        for (var value = 0; value <= byte.MaxValue; value++)
        {
            var color = new WeatherRgba((byte)value, (byte)(byte.MaxValue - value), (byte)(value ^ 0x5A), 0);

            var text = WeatherStructRows.ColorText(color);

            var (decimals, hex) = Parse(text);
            Assert.Equal((color.R, color.G, color.B), decimals);
            Assert.Equal((color.R, color.G, color.B), hex);
            Assert.Equal(text, text.ToUpperInvariant());
        }

        Assert.Equal("#9DACA4 RGB(157,172,164)", WeatherStructRows.ColorText(new WeatherRgba(157, 172, 164, 0)));
    }

    /// <summary>
    ///     The fourth stored byte is in neither the text nor the swatch, and the model keeps it: Skyrim's FX glare rows
    ///     (NAM2 and NAM3, BMT's Moon and Sun Glare Color, of FXWthrSunlight and six more in Skyrim.esm) store
    ///     FF FF FF FF, read by the real reader (MiscEnvironmentHandler.ReadWeatherRgbRow), and show 255, 255, 255, the
    ///     three numbers the Creation Kit's R, G and B boxes take. Near miss: the base's "RGBA(255,255,255,255)".
    /// </summary>
    [Fact]
    public void The_fourth_byte_stays_in_the_model_and_out_of_the_text()
    {
        byte[] stored = [.. Enumerable.Repeat((byte)0xFF, 16)];

        var glare = MiscEnvironmentHandler.ReadWeatherRgbRow(stored, false);
        var row = WeatherStructRows.Row("Sun Glare Color", "General", glare, WeatherStructRowsTests.Label, null);

        Assert.Equal((byte)0xFF, glare.Sunrise.A);
        Assert.NotNull(row);
        Assert.Equal(SunGlareLines, WeatherStructRowsTests.Items(row));
        Assert.All(row.SubItems!, line => Assert.Equal(new RgbSwatch(255, 255, 255), line.Swatch));
        Assert.Equal(WeatherStructRows.ColorText(new WeatherRgba(1, 2, 3, 0)),
            WeatherStructRows.ColorText(new WeatherRgba(1, 2, 3, 0x7F)));
        Assert.DoesNotContain("RGBA", WeatherStructRows.ColorText(glare.Day), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Directional Ambient is the model's mean of the DALC cube, built with the fourth byte 255 (WeatherAmbientCube
    ///     .Mean), which no record stores: its rows no longer show that 255. A Skyrim cube read from stored bytes (one
    ///     DALC, 32 bytes: six directions, Specular, Fresnel Power) writes each direction in the same notation, its
    ///     fourth bytes left out (here 0x7F, as the ambient cube of Fallout4.esm's IstWeather, 0x000016EC, stores in
    ///     places).
    /// </summary>
    [Fact]
    public void Directional_ambient_shows_no_made_up_or_stored_fourth_byte()
    {
        var dalc = new byte[32];
        for (var direction = 0; direction < 7; direction++)
        {
            dalc[direction * 4] = (byte)(10 * (direction + 1));
            dalc[direction * 4 + 1] = (byte)(10 * (direction + 1) + 1);
            dalc[direction * 4 + 2] = (byte)(10 * (direction + 1) + 2);
            dalc[direction * 4 + 3] = 0x7F;
        }

        BinaryPrimitives.WriteSingleLittleEndian(dalc.AsSpan(28), 1.5f);
        var cube = MiscEnvironmentHandler.ReadDirectionalAmbientCube(dalc, false);
        var weather = new WeatherRecord
        {
            FormId = 0x400,
            DirectionalAmbient = new WeatherColor(cube.Mean, cube.Mean, cube.Mean, cube.Mean),
            DirectionalAmbientCubes = new WeatherTimeBands<WeatherAmbientCube>(cube, cube, cube, cube)
        };

        var rows = WeatherStructRowsTests.ReflectionRoute(weather, null);

        Assert.Equal((byte)255, cube.Mean.A);
        var ambient = Assert.Single(rows, row => row.Name == "Directional Ambient");
        Assert.All(ambient.SubItems!, line => Assert.Equal("#232425 RGB(35,36,37)", line.Value));
        var cubes = Assert.Single(rows, row => row.Name == "Directional Ambient Cubes");
        Assert.All(cubes.SubItems!, line => Assert.StartsWith(
            "Positive X: #0A0B0C RGB(10,11,12); Negative X: #141516 RGB(20,21,22); ", line.Value,
            StringComparison.Ordinal));
        Assert.All(cubes.SubItems!, line => Assert.EndsWith(
            "; Specular: #464748 RGB(70,71,72); Fresnel Power: 1.50", line.Value, StringComparison.Ordinal));
        Assert.All(rows.SelectMany(row => row.SubItems!), line =>
            Assert.DoesNotContain("127", line.Value, StringComparison.Ordinal));
    }

    // The decimal channels and the hex bytes of a color's text, each checked for its form: "#", six uppercase
    // hex digits, " RGB(", three decimal numbers of one to three digits joined by commas, ")".
    private static ((byte, byte, byte) Decimals, (byte, byte, byte) Hex) Parse(string text)
    {
        Assert.StartsWith("#", text, StringComparison.Ordinal);
        Assert.Equal(7, text.IndexOf(" RGB(", StringComparison.Ordinal));
        Assert.EndsWith(")", text, StringComparison.Ordinal);
        var channels = text[12..^1].Split(',');
        Assert.Equal(3, channels.Length);
        Assert.All(channels, channel => Assert.InRange(channel.Length, 1, 3));
        var hex = text[1..7];
        Assert.All(hex, digit => Assert.True(char.IsAsciiHexDigitUpper(digit), text));

        static byte ParseDecimal(string number) =>
            byte.Parse(number, NumberStyles.None, CultureInfo.InvariantCulture);

        byte ParseHex(int index) => byte.Parse(hex.AsSpan(index * 2, 2), NumberStyles.AllowHexSpecifier,
            CultureInfo.InvariantCulture);

        return ((ParseDecimal(channels[0]), ParseDecimal(channels[1]), ParseDecimal(channels[2])),
            (ParseHex(0), ParseHex(1), ParseHex(2)));
    }
}
