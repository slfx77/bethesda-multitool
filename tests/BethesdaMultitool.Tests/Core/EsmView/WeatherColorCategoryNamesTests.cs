using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>
///     WEATHER-LABELS-1, default suite: a weather's Colors (NAM0) groups are named by their position for the record's
///     game (WeatherStructRows.ColorItems, WeatherColorCategoryNames), where WEATHER-PRES-1 left every group unnamed (an
///     8 epx gap between them and nothing else). Each game's NAM0 is synthetic bytes in its stored layout, read by the
///     real reader (MiscEnvironmentHandler.ReadWeatherColors for Oblivion, Fallout 3 and New Vegas, ReadWeatherColors-
///     Modern at the game's stride for the Creation games). Band b of category c stores R = c, G = b, B = 64, A = 0, so a
///     group's lines show which stored category it is. The expected names are typed here from xEdit's wbWeatherColors
///     (Sample/Reference_Code/TES5Edit/Core/wbDefinitionsCommon.pas:7609-7657), not taken from the table under test.
///     Near miss for every game: WeatherStructRows.ItemRow, the route at the base, gives the same group with no name.
/// </summary>
public sealed class WeatherColorCategoryNamesTests
{
    private static readonly string[] OblivionNames =
    [
        "Sky-Upper", "Fog", "Clouds-Lower", "Ambient", "Sunlight", "Sun", "Stars", "Sky-Lower", "Horizon",
        "Clouds-Upper"
    ];

    private static readonly string[] Fallout3Names =
    [
        "Sky-Upper", "Fog", "Unused", "Ambient", "Sunlight", "Sun", "Stars", "Sky-Lower", "Horizon", "Clouds (Unused)"
    ];

    private static readonly string[] SkyrimNames =
    [
        "Sky-Upper", "Fog Near", "Unused", "Ambient", "Sunlight", "Sun", "Stars", "Sky-Lower", "Horizon",
        "Effect Lighting", "Cloud LOD Diffuse", "Cloud LOD Ambient", "Fog Far", "Sky Statics", "Water Multiplier",
        "Sun Glare", "Moon Glare"
    ];

    private static readonly string[] Fallout4Names =
    [
        "Sky-Upper", "Fog Near", "Unused", "Ambient", "Sunlight", "Sun", "Stars", "Sky-Lower", "Horizon",
        "Effect Lighting", "Cloud LOD Diffuse", "Cloud LOD Ambient", "Fog Far", "Sky Statics", "Water Multiplier",
        "Sun Glare", "Moon Glare", "Fog Near High", "Fog Far High"
    ];

    private static readonly string[] FourBandNames = ["Sunrise", "Day", "Sunset", "Night"];

    private static readonly string[] SixBandNames = ["Sunrise", "Day", "Sunset", "Night", "High Noon", "Midnight"];

    private static readonly string[] EightBandNames =
        ["Sunrise", "Day", "Sunset", "Night", "Early Sunrise", "Late Sunrise", "Early Sunset", "Late Sunset"];

    [Fact]
    public void Oblivion_names_its_cloud_colors_at_positions_two_and_nine()
    {
        var colors = MiscEnvironmentHandler.ReadWeatherColors(Nam0(10, 4), false, 4);

        var items = WeatherStructRows.ColorItems(colors, BethesdaGame.Oblivion, WeatherStructRowsTests.Label, null);

        Assert.Equal(OblivionNames, items.Select(item => item.Name));
        AssertGroups(items, FourBandNames);
        AssertItemRowStaysUnnamed(colors);
    }

    /// <summary>
    ///     Fallout 3's ten categories: position 2 is 'Unused' and 9 'Clouds (Unused)', where the same bytes read as an
    ///     Oblivion weather are its two cloud colors. Near miss: a table keyed by layout alone (the reader reads both the
    ///     same way), which would give Fallout 3 Oblivion's cloud names.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Fallout_3_names_positions_two_and_nine_unused_where_Oblivion_has_clouds(bool bigEndian)
    {
        var colors = MiscEnvironmentHandler.ReadWeatherColors(Nam0(10, 4, bigEndian), bigEndian, 4);

        var items = WeatherStructRows.ColorItems(colors, BethesdaGame.Fallout3, WeatherStructRowsTests.Label, null);

        Assert.Equal(Fallout3Names, items.Select(item => item.Name));
        AssertGroups(items, FourBandNames);
        var oblivion = WeatherStructRows.ColorItems(colors, BethesdaGame.Oblivion, WeatherStructRowsTests.Label, null);
        Assert.Equal("Clouds-Lower", oblivion[2].Name);
        Assert.Equal("Clouds-Upper", oblivion[9].Name);
        Assert.Equal(oblivion.Select(LineText), items.Select(LineText));
    }

    [Fact]
    public void New_Vegas_names_its_ten_six_band_categories_as_Fallout_3_does()
    {
        var colors = MiscEnvironmentHandler.ReadWeatherColors(Nam0(10, 6), false, 6);

        var items = WeatherStructRows.ColorItems(colors, BethesdaGame.FalloutNewVegas, WeatherStructRowsTests.Label,
            null);

        Assert.Equal(Fallout3Names, items.Select(item => item.Name));
        AssertGroups(items, SixBandNames);
        AssertItemRowStaysUnnamed(colors);
    }

    /// <summary>
    ///     Skyrim (original and Special Edition read as one game): seventeen positions, 'Fog Near' at 1 and 'Effect
    ///     Lighting' at 9. Control: positions 17 and 18, which xEdit gives Fallout 4, Fallout 76 and Starfield only
    ///     (IsFO4Plus), stay unnamed for a Skyrim weather that stored them. Near miss: one modern table for every
    ///     Creation game.
    /// </summary>
    [Fact]
    public void Skyrim_names_seventeen_categories_and_no_fallout_4_fog_heights()
    {
        var stride = MiscEnvironmentHandler.ModernWeatherStride(BethesdaGame.Skyrim, 44);
        var colors = MiscEnvironmentHandler.ReadWeatherColorsModern(Nam0(19, stride / 4), false, stride);

        var items = WeatherStructRows.ColorItems(colors, BethesdaGame.Skyrim, WeatherStructRowsTests.Label, null);

        Assert.Equal(16, stride);
        Assert.Equal(19, items.Count);
        Assert.Equal(SkyrimNames, items.Take(17).Select(item => item.Name));
        Assert.Equal("", items[17].Name);
        Assert.Equal("", items[18].Name);
        AssertGroups(items, FourBandNames);
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    [InlineData(BethesdaGame.Starfield)]
    public void A_wide_band_creation_weather_names_its_nineteen_categories(BethesdaGame game)
    {
        var stride = MiscEnvironmentHandler.ModernWeatherStride(game, 131);
        var colors = MiscEnvironmentHandler.ReadWeatherColorsModern(Nam0(19, stride / 4), false, stride);

        var items = WeatherStructRows.ColorItems(colors, game, WeatherStructRowsTests.Label, null);

        Assert.Equal(32, stride);
        Assert.Equal(Fallout4Names, items.Select(item => item.Name));
        AssertGroups(items, EightBandNames);
        AssertItemRowStaysUnnamed(colors);
    }

    /// <summary>
    ///     Control: a game whose WTHR no definition the repository holds names (Morrowind has none in xEdit; an unknown
    ///     game) keeps every group unnamed, with the same lines as a named game's. Near miss: a table that falls back to
    ///     New Vegas's order (WeatherColorType's) for any game.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Morrowind)]
    [InlineData(BethesdaGame.Unknown)]
    public void An_ungrounded_game_leaves_every_group_unnamed(BethesdaGame game)
    {
        var colors = MiscEnvironmentHandler.ReadWeatherColors(Nam0(10, 6), false, 6);

        var items = WeatherStructRows.ColorItems(colors, game, WeatherStructRowsTests.Label, null);
        var named = WeatherStructRows.ColorItems(colors, BethesdaGame.FalloutNewVegas, WeatherStructRowsTests.Label,
            null);

        Assert.Equal(10, items.Count);
        Assert.All(items, item => Assert.Equal("", item.Name));
        Assert.Equal(named.Select(LineText), items.Select(LineText));
        Assert.Null(WeatherColorCategoryNames.Key(game, 0));
        Assert.Null(WeatherColorCategoryNames.Key(BethesdaGame.FalloutNewVegas, -1));
        Assert.Null(WeatherColorCategoryNames.Key(BethesdaGame.FalloutNewVegas, 10));
    }

    // Every group a line group of the stored bands in order, its value empty, line b of group c "RGB(c,b,64) #ccbb40"
    // (c and b in two hex digits) with the swatch (c, b, 64): the name is the group's own, the lines are
    // WEATHER-PRES-1's in WEATHER-RGB-1's notation.
    private static void AssertGroups(List<EsmPropertyEntry> items, string[] bandNames)
    {
        for (var category = 0; category < items.Count; category++)
        {
            var item = items[category];
            Assert.True(item.IsLineGroup);
            Assert.Equal("", item.Value);
            Assert.Null(item.Swatch);
            Assert.Equal(bandNames, item.SubItems!.Select(line => line.Name));
            for (var band = 0; band < bandNames.Length; band++)
            {
                Assert.Equal("RGB(" + category.ToString(CultureInfo.InvariantCulture) + "," +
                             band.ToString(CultureInfo.InvariantCulture) + ",64) #" +
                             category.ToString("X2", CultureInfo.InvariantCulture) +
                             band.ToString("X2", CultureInfo.InvariantCulture) + "40", item.SubItems![band].Value);
                Assert.Equal(new RgbSwatch((byte)category, (byte)band, 64), item.SubItems![band].Swatch);
            }
        }
    }

    // A consistency check, not a near miss: ItemRow, the one-item route other lists keep, still gives a group no name.
    private static void AssertItemRowStaysUnnamed(List<WeatherColor> colors)
    {
        Assert.All(colors, color =>
        {
            var item = WeatherStructRows.ItemRow(color, WeatherStructRowsTests.Label, null);
            Assert.NotNull(item);
            Assert.Equal("", item.Name);
        });
    }

    private static string LineText(EsmPropertyEntry item)
    {
        return string.Join("; ", item.SubItems!.Select(line => line.Name + ": " + line.Value));
    }

    // NAM0 of `categories` categories of `bands` RGBA bands, each band one uint (R its low byte) in the record's byte
    // order, as MiscEnvironmentHandler.ReadRgba reads it.
    private static byte[] Nam0(int categories, int bands, bool bigEndian = false)
    {
        var data = new byte[categories * bands * 4];
        for (var category = 0; category < categories; category++)
        {
            for (var band = 0; band < bands; band++)
            {
                var value = (uint)category | ((uint)band << 8) | (64u << 16);
                var slot = data.AsSpan((category * bands + band) * 4, 4);
                if (bigEndian)
                {
                    BinaryPrimitives.WriteUInt32BigEndian(slot, value);
                }
                else
                {
                    BinaryPrimitives.WriteUInt32LittleEndian(slot, value);
                }
            }
        }

        return data;
    }
}
