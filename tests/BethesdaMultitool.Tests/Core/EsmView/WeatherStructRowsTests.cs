using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Games;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.EsmTestRecordBuilder;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>
///     FO3-WEATHER-STRUCTS, default suite. A typed weather (WTHR) reaches the Records view through the reflection route
///     (EsmBrowserTreeBuilder.BuildProperties, then EsmPropertyFormatter.TryAddCommonProperty, App code no test
///     compiles): a struct field, one that is no list, no flag set and no reference, used to fall to
///     FormatPropertyValue's value.ToString(), the model's record text, in which every absent member is empty
///     ("HighNoon = , ..."). The route now asks WeatherStructRows.Row first. <see cref="ReflectionRoute" /> replays
///     that step for every property of the record, in reflection order, with <see cref="Label" /> standing for the
///     panel's FormatPropertyName (the same spacing). The weather is read by the real reader
///     (MiscEnvironmentHandler.ParseWeather) from synthetic bytes shaped as measured
///     (FO3-WEATHER-STRUCTS/measure/fo3-pc.txt, fo3-x360.txt, fnv-pc.txt, imad-edids.txt).
/// </summary>
public sealed class WeatherStructRowsTests
{
    private const uint MegatonFalloutDecay = 0x0006A076;

    private const string FourBandColorText =
        "Sunrise: RGB(1,2,3) #010203; Day: RGB(5,6,7) #050607; Sunset: RGB(9,10,11) #090A0B; " +
        "Night: RGB(13,14,15) #0D0E0F";

    private static readonly string[] FourBandColorLines =
    [
        "Sunrise|RGB(1,2,3) #010203", "Day|RGB(5,6,7) #050607", "Sunset|RGB(9,10,11) #090A0B",
        "Night|RGB(13,14,15) #0D0E0F"
    ];

    private static readonly RgbSwatch?[] FourBandSwatches =
        [new RgbSwatch(1, 2, 3), new RgbSwatch(5, 6, 7), new RgbSwatch(9, 10, 11), new RgbSwatch(13, 14, 15)];

    private static readonly RgbSwatch?[] SunGlareSwatches =
        [new RgbSwatch(10, 20, 30), new RgbSwatch(40, 50, 60), new RgbSwatch(70, 80, 90), new RgbSwatch(1, 2, 3)];

    private static readonly string[] SixBandNames = ["Sunrise", "Day", "Sunset", "Night", "High Noon", "Midnight"];

    private static readonly RgbSwatch?[] GlareSwatches =
        [new RgbSwatch(200, 100, 50), new RgbSwatch(1, 2, 3), new RgbSwatch(0, 0, 0), new RgbSwatch(255, 255, 255)];

    // MegatonFalloutDecay's four bands \0IAD..\3IAD and their IMADs, on the Fallout 3 PC and Xbox 360 masters alike.
    private static readonly (int Band, uint FormId)[] MegatonBands =
    [
        (0, 0x0006A082u), (1, 0x0006A085u), (2, 0x0006A07Au), (3, 0x0006A084u)
    ];

    // Its 15-byte DATA as stored (both masters): bytes 1 and 2 (45, 45) are unused after Oblivion.
    private static readonly byte[] MegatonData =
        [0x32, 0x2D, 0x2D, 0x57, 0x40, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x01, 0x00, 0x00, 0x00];

    // New Vegas NVWastelandClearEast 0x00176575 stores five bands, \0IAD..\4IAD (High Noon, no Midnight).
    private static readonly (int Band, uint FormId)[] ClearEastBands =
    [
        (0, 0x00173568u), (1, 0x00173568u), (2, 0x00173568u), (3, 0x000CEE1Bu), (4, 0x00173568u)
    ];

    internal static readonly string[] MegatonModifierRows =
    [
        "Sunrise|MegatonFalloutDecaySunriseISFX (0x0006A082)",
        "Day|MegatonFalloutDecayDayISFX (0x0006A085)",
        "Sunset|MegatonFalloutDecaySunsetISFX (0x0006A07A)",
        "Night|MegatonFalloutDecayNightISFX (0x0006A084)"
    ];

    internal static readonly string[] MegatonDataRows =
    [
        "Wind Speed|50",
        "Trans Delta|87",
        "Sun Glare|64",
        "Sun Damage|0",
        "Precipitation Begin Fade In|0",
        "Precipitation End Fade Out|0",
        "Thunder Lightning Begin Fade In|0",
        "Thunder Lightning End Fade Out|0",
        "Thunder Lightning Frequency|255",
        "Flags|1",
        "Lightning Color|RGB(0,0,0) #000000"
    ];

    private static readonly string[] FalloutThreeStructFields = ["Data", "Image Space Modifiers"];

    private static readonly string[] ClearEastRows =
    [
        "Sunrise|0x00173568", "Day|0x00173568", "Sunset|0x00173568", "Night|0x000CEE1B", "High Noon|0x00173568"
    ];

    private static readonly string[] DayOnlyRows = ["Day|0x0002ED22"];

    private static readonly string[] SkyrimImageSpaceNames = ["Sunrise", "Day", "Sunset", "Night"];

    private static readonly string[] Fallout4ImageSpaceNames =
        ["Sunrise", "Day", "Sunset", "Night", "Early Sunrise", "Late Sunrise", "Early Sunset", "Late Sunset"];

    private static readonly string[] OblivionDataRows =
    [
        "Wind Speed|10",
        "Cloud Speed Lower|20",
        "Cloud Speed Upper|30",
        "Trans Delta|40",
        "Sun Glare|50",
        "Sun Damage|60",
        "Precipitation Begin Fade In|70",
        "Precipitation End Fade Out|80",
        "Thunder Lightning Begin Fade In|90",
        "Thunder Lightning End Fade Out|100",
        "Thunder Lightning Frequency|110",
        "Flags|2",
        "Lightning Color|RGB(1,2,3) #010203"
    ];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Fallout_3_weather_shows_its_image_space_bands_and_its_data_members_with_values(bool bigEndian)
    {
        var weather = ParseWeather(BethesdaGame.Fallout3, bigEndian, MegatonData, MegatonBands);

        var rows = ReflectionRoute(weather, MegatonResolver());

        // Only the two struct fields this record stores take a struct row; every other property stays on its route.
        Assert.Equal(FalloutThreeStructFields, rows.Select(row => row.Name).Order(StringComparer.Ordinal));
        var modifiers = Assert.Single(rows, row => row.Name == "Image Space Modifiers");
        Assert.True(modifiers.IsExpandable);
        Assert.Equal(MegatonModifierRows, Items(modifiers));
        Assert.Equal(0x0006A082u, modifiers.SubItems![0].LinkedFormId);
        Assert.Equal(0x0006A084u, modifiers.SubItems![3].LinkedFormId);
        var data = Assert.Single(rows, row => row.Name == "Data");
        Assert.Equal(MegatonDataRows, Items(data));
        Assert.All(rows.SelectMany(row => row.SubItems!), item => Assert.False(string.IsNullOrEmpty(item.Value)));

        // Near miss, today's route: the same model printed as its record text (FormatPropertyValue's last line), the
        // look's 04-weather.png: absent members empty and no sub-row.
        var modifiersText = weather.ImageSpaceModifiers!.ToString();
        Assert.Contains("Sunrise = 434306", modifiersText, StringComparison.Ordinal);
        Assert.Contains("HighNoon = , Midnight = ,", modifiersText, StringComparison.Ordinal);
        Assert.Contains("CloudSpeedLower = , CloudSpeedUpper = ,", weather.Data!.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_New_Vegas_weather_shows_its_high_noon_band_and_no_empty_midnight()
    {
        var weather = ParseWeather(BethesdaGame.FalloutNewVegas, false, MegatonData, ClearEastBands);

        var row = WeatherStructRows.Row("Image Space Modifiers", "General", weather.ImageSpaceModifiers, Label, null);

        Assert.NotNull(row);
        Assert.Equal(ClearEastRows, Items(row));
        Assert.All(row.SubItems!, item => Assert.NotNull(item.LinkedFormId));
        // Near miss: the record text of the same five bands still shows an empty Midnight.
        Assert.Contains("Midnight = ,", weather.ImageSpaceModifiers!.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void An_authored_zero_band_shows_its_zero_without_a_link()
    {
        var weather = ParseWeather(BethesdaGame.FalloutNewVegas, true, MegatonData,
            (0, 0x0100_0100u), (1, 0x0100_0101u), (2, 0x0100_0102u), (3, 0x0100_0103u), (4, 0u), (5, 0x0100_0105u));

        var row = WeatherStructRows.Row("Image Space Modifiers", "General", weather.ImageSpaceModifiers, Label, null);

        Assert.NotNull(row);
        var highNoon = Assert.Single(row.SubItems!, item => item.Name == "High Noon");
        Assert.Equal("0x00000000", highNoon.Value);
        Assert.Null(highNoon.LinkedFormId);
        var midnight = Assert.Single(row.SubItems!, item => item.Name == "Midnight");
        Assert.Equal(0x0100_0105u, midnight.LinkedFormId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_base_band_the_record_does_not_store_has_no_row(bool bigEndian)
    {
        // UrbanOvercast01Intro01 0x00022BD5 stores \1IAD alone (0x0002ED22; measure/fo3-pc-urbanovercast.txt): the
        // reader fills Sunrise, Sunset and Night with 0.
        var weather = ParseWeather(BethesdaGame.Fallout3, bigEndian, MegatonData, (1, 0x0002ED22u));

        var row = WeatherStructRows.Row("Image Space Modifiers", "General", weather.ImageSpaceModifiers, Label, null);

        Assert.NotNull(row);
        Assert.Equal(DayOnlyRows, Items(row));
        // Near miss: the model holds the filled zeros, which a row per base band would show as "0x00000000".
        Assert.Equal(0u, weather.ImageSpaceModifiers!.Sunrise);
        Assert.Equal(0u, weather.ImageSpaceModifiers.Night);
    }

    [Fact]
    public void A_weather_whose_every_stored_band_is_zero_has_an_empty_row()
    {
        var bands = new WeatherTimeBands<uint>(0, 0, 0, 0);

        var row = WeatherStructRows.Row("Image Space Modifiers", "General", bands, Label, null);

        // The panel's hook adds no row for it (EsmPropertyFormatter.TryAddCommonProperty: SubItems empty).
        Assert.NotNull(row);
        Assert.Empty(row.SubItems!);
    }

    [Fact]
    public void A_color_and_a_cloud_layer_list_item_show_their_stored_bands()
    {
        var color = new WeatherColor(new WeatherRgba(1, 2, 3, 4), new WeatherRgba(5, 6, 7, 8),
            new WeatherRgba(9, 10, 11, 12), new WeatherRgba(13, 14, 15, 16));
        var layer = new WeatherCloudLayer
        {
            SourceIndex = 1,
            Texture = @"sky\cloudsupper.dds",
            SpeedU = 0.1f,
            SpeedV = 0f,
            Color = color
        };

        Assert.Equal(FourBandColorText, WeatherStructRows.ItemText(color, Label, null));
        Assert.Equal(@"Source Index: 1; Texture: sky\cloudsupper.dds; Speed U: 0.10; Speed V: 0.00; Color: [" +
                     FourBandColorText + "]", WeatherStructRows.ItemText(layer, Label, null));

        // Near miss, today's list item: the reflection walk printed the Bands member as its record text (empty High
        // Noon) and the High Noon and Midnight projections, which repeat Day and Night for a four-band color.
        Assert.Contains("HighNoon = , Midnight = ,", "Bands: " + color.Bands, StringComparison.Ordinal);
        Assert.Equal(color.Day, color.HighNoon);
        Assert.DoesNotContain("High Noon", WeatherStructRows.ItemText(color, Label, null), StringComparison.Ordinal);
    }

    [Fact]
    public void A_six_band_color_shows_high_noon_and_midnight()
    {
        var color = new WeatherColor(new WeatherRgba(1, 1, 1, 0), new WeatherRgba(2, 2, 2, 0),
            new WeatherRgba(3, 3, 3, 0), new WeatherRgba(4, 4, 4, 0), new WeatherRgba(5, 5, 5, 0),
            new WeatherRgba(6, 6, 6, 0));

        var text = WeatherStructRows.ItemText(color, Label, null);

        Assert.EndsWith("; High Noon: RGB(5,5,5) #050505; Midnight: RGB(6,6,6) #060606", text,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     WEATHER-PRES-1, the owner's November 23 note on the New Vegas Records card ("line breaks between each time
    ///     of day"): a color list item (Colors, Cloud Colors) is a line group, one line per stored band, where it was
    ///     one "; "-joined line. Each line carries its band's stored red, green and blue as its swatch. Near miss: the
    ///     item's one line (ItemText), still what a cloud layer's bracketed color shows.
    /// </summary>
    [Fact]
    public void A_color_list_item_is_a_line_per_time_of_day_with_its_swatch()
    {
        var color = new WeatherColor(new WeatherRgba(1, 2, 3, 4), new WeatherRgba(5, 6, 7, 8),
            new WeatherRgba(9, 10, 11, 12), new WeatherRgba(13, 14, 15, 16));

        var item = WeatherStructRows.ItemRow(color, Label, null);

        Assert.NotNull(item);
        Assert.True(item.IsLineGroup);
        Assert.False(item.IsExpandable);
        Assert.Equal("", item.Name);
        Assert.Equal("", item.Value);
        Assert.Null(item.Swatch);
        Assert.Equal(FourBandColorLines, Items(item));
        Assert.Equal(FourBandSwatches, item.SubItems!.Select(line => line.Swatch));
        Assert.All(item.SubItems!, line => Assert.DoesNotContain(";", line.Value, StringComparison.Ordinal));

        // Near miss, the line HEAD drew: every band on one line.
        Assert.Equal(FourBandColorText, WeatherStructRows.ItemText(color, Label, null));
    }

    [Fact]
    public void A_six_band_color_item_has_a_high_noon_and_a_midnight_line()
    {
        var color = new WeatherColor(new WeatherRgba(1, 1, 1, 0), new WeatherRgba(2, 2, 2, 0),
            new WeatherRgba(3, 3, 3, 0), new WeatherRgba(4, 4, 4, 0), new WeatherRgba(5, 5, 5, 0),
            new WeatherRgba(6, 6, 6, 0));

        var item = WeatherStructRows.ItemRow(color, Label, null);

        Assert.NotNull(item);
        Assert.Equal(SixBandNames, item.SubItems!.Select(line => line.Name));
        Assert.Equal("RGB(5,5,5) #050505", item.SubItems![4].Value);
        Assert.Equal(new RgbSwatch(5, 5, 5), item.SubItems![4].Swatch);
        Assert.Equal(new RgbSwatch(6, 6, 6), item.SubItems![5].Swatch);
    }

    [Fact]
    public void A_creation_color_item_has_its_four_transition_lines_in_stored_order()
    {
        var bands = new WeatherTimeBands<WeatherRgba>(new WeatherRgba(1, 0, 0, 0), new WeatherRgba(2, 0, 0, 0),
            new WeatherRgba(3, 0, 0, 0), new WeatherRgba(4, 0, 0, 0))
        {
            EarlySunrise = new WeatherRgba(5, 0, 0, 0),
            LateSunrise = new WeatherRgba(6, 0, 0, 0),
            EarlySunset = new WeatherRgba(7, 0, 0, 0),
            LateSunset = new WeatherRgba(8, 0, 0, 0)
        };

        var item = WeatherStructRows.ItemRow(new WeatherColor(bands), Label, null);

        Assert.NotNull(item);
        Assert.Equal(Fallout4ImageSpaceNames, item.SubItems!.Select(line => line.Name));
        Assert.Equal(Enumerable.Range(1, 8).Select(red => (byte)red),
            item.SubItems!.Select(line => line.Swatch!.Value.R));
    }

    /// <summary>
    ///     The swatch is the stored bytes, no more: red, green and blue as stored, the fourth byte in neither the
    ///     swatch nor the text (WEATHER-RGB-1). Skyrim's glare row (a WeatherColor field) and DATA's lightning color
    ///     take one; every other DATA member and an image-space band take none. Near miss: a swatch that took the
    ///     fourth byte or a converted value.
    /// </summary>
    [Fact]
    public void A_color_member_carries_its_stored_rgb_and_no_other_member_a_swatch()
    {
        var glare = new WeatherColor(new WeatherRgba(200, 100, 50, 40), new WeatherRgba(1, 2, 3, 255),
            new WeatherRgba(0, 0, 0, 0), new WeatherRgba(255, 255, 255, 0));
        byte[] stored = [10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110, 2, 1, 2, 3];
        var data = MiscEnvironmentHandler.ReadWeatherData(stored, BethesdaGame.Oblivion);

        var glareRow = WeatherStructRows.Row("Sun Glare Color", "General", glare, Label, null);
        var dataRow = WeatherStructRows.Row("Data", "General", data, Label, null);
        var bandsRow = WeatherStructRows.Row("Image Space Modifiers", "General",
            new WeatherTimeBands<uint>(0x0001_0000, 0x0001_0001, 0x0001_0002, 0x0001_0003), Label, null);

        Assert.NotNull(glareRow);
        Assert.Equal(GlareSwatches, glareRow.SubItems!.Select(line => line.Swatch));
        Assert.Equal("RGB(200,100,50) #C86432", glareRow.SubItems![0].Value);
        Assert.NotNull(dataRow);
        var lightning = Assert.Single(dataRow.SubItems!, line => line.Swatch is not null);
        Assert.Equal("Lightning Color", lightning.Name);
        Assert.Equal(new RgbSwatch(1, 2, 3), lightning.Swatch);
        Assert.NotNull(bandsRow);
        Assert.All(bandsRow.SubItems!, line => Assert.Null(line.Swatch));
    }

    /// <summary>
    ///     Directional Ambient is the model's mean of the DALC cube (WeatherRecord.DirectionalAmbient, a compatibility
    ///     projection), not stored bytes: through the reflection route its band rows keep their text and take no
    ///     swatch, where the same WeatherColor as Sun Glare Color takes one per band. Near miss: HEAD of this package,
    ///     which drew the mean as if it were stored.
    /// </summary>
    [Fact]
    public void Directional_ambient_takes_no_swatch_and_sun_glare_does()
    {
        var color = new WeatherColor(new WeatherRgba(10, 20, 30, 255), new WeatherRgba(40, 50, 60, 255),
            new WeatherRgba(70, 80, 90, 255), new WeatherRgba(1, 2, 3, 255));
        var weather = new WeatherRecord { FormId = 0x400, DirectionalAmbient = color, SunGlareColor = color };

        var rows = ReflectionRoute(weather, null);

        var ambient = Assert.Single(rows, row => row.Name == "Directional Ambient");
        var glare = Assert.Single(rows, row => row.Name == "Sun Glare Color");
        Assert.Equal(Items(glare), Items(ambient));
        Assert.All(ambient.SubItems!, line => Assert.Null(line.Swatch));
        Assert.Equal(SunGlareSwatches, glare.SubItems!.Select(line => line.Swatch));
    }

    [Fact]
    public void A_cloud_layer_and_a_cloud_alpha_item_keep_their_one_line()
    {
        var layer = new WeatherCloudLayer
        {
            SourceIndex = 1,
            Texture = @"sky\cloudsupper.dds",
            SpeedU = 0.1f,
            SpeedV = 0f,
            Color = new WeatherColor(new WeatherRgba(1, 2, 3, 4), new WeatherRgba(5, 6, 7, 8),
                new WeatherRgba(9, 10, 11, 12), new WeatherRgba(13, 14, 15, 16))
        };
        var alpha = new WeatherCloudAlpha(1f, 0.5f, 0.25f, 0f);

        var layerItem = WeatherStructRows.ItemRow(layer, Label, null);
        var alphaItem = WeatherStructRows.ItemRow(alpha, Label, null);

        Assert.NotNull(layerItem);
        Assert.False(layerItem.IsLineGroup);
        Assert.Null(layerItem.SubItems);
        Assert.Null(layerItem.Swatch);
        Assert.Equal(WeatherStructRows.ItemText(layer, Label, null), layerItem.Value);
        Assert.NotNull(alphaItem);
        Assert.False(alphaItem.IsLineGroup);
        Assert.Equal("Sunrise: 1.00; Day: 0.50; Sunset: 0.25; Night: 0.00", alphaItem.Value);
        Assert.Null(WeatherStructRows.ItemRow(new WeatherSound { SoundFormId = 0x0001_0000, Type = 2 }, Label, null));
        Assert.Null(WeatherStructRows.ItemRow(0.5f, Label, null));
    }

    /// <summary>The panel's copy of a row (PanelRowRules) keeps the swatch and the line group.</summary>
    [Fact]
    public void A_copied_entry_keeps_its_swatch_and_its_line_group()
    {
        var source = new EsmPropertyEntry
        {
            Name = "Day",
            Value = "RGB(1,2,3) #010203",
            Swatch = new RgbSwatch(1, 2, 3),
            IsLineGroup = true
        };

        var copy = new EsmPropertyEntry(source);

        Assert.Equal(new RgbSwatch(1, 2, 3), copy.Swatch);
        Assert.True(copy.IsLineGroup);
        Assert.Null(new EsmPropertyEntry(new EsmPropertyEntry()).Swatch);
    }

    [Fact]
    public void Oblivion_data_shows_its_cloud_speeds_and_its_hdr_fourteen_values()
    {
        byte[] stored = [10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110, 2, 1, 2, 3];
        var data = MiscEnvironmentHandler.ReadWeatherData(stored, BethesdaGame.Oblivion);
        var hdrBytes = new byte[56];
        for (var i = 0; i < 14; i++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(hdrBytes.AsSpan(i * 4), 0.25f * (i + 1));
        }

        var hdr = MiscEnvironmentHandler.ReadWeatherHdr(hdrBytes, false);

        var dataRow = WeatherStructRows.Row("Data", "General", data, Label, null);
        var hdrRow = WeatherStructRows.Row("Hdr", "General", hdr, Label, null);

        Assert.NotNull(dataRow);
        Assert.Equal(OblivionDataRows, Items(dataRow));
        Assert.NotNull(hdrRow);
        Assert.Equal(14, hdrRow.SubItems!.Count);
        Assert.Equal("Eye Adapt Speed|0.25", Items(hdrRow)[0]);
        Assert.Equal("Tree Dimmer|3.50", Items(hdrRow)[13]);
        // Near miss: Oblivion's record text leaves the Fallout 4 wind tail empty.
        Assert.Contains("WindDirection = ,", data.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Skyrim_shows_four_image_space_bands_and_Fallout_4_eight()
    {
        var stored = new byte[32];
        for (var i = 0; i < 8; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(stored.AsSpan(i * 4), 0x0001_0000u + (uint)i);
        }

        var skyrim = MiscEnvironmentHandler.ReadWeatherImageSpaces(stored.AsSpan(0, 16), false, 4);
        var fallout4 = MiscEnvironmentHandler.ReadWeatherImageSpaces(stored, false, 8);

        var skyrimRow = WeatherStructRows.Row("Image Space Modifiers", "General", skyrim, Label, null);
        var fallout4Row = WeatherStructRows.Row("Image Space Modifiers", "General", fallout4, Label, null);

        Assert.NotNull(skyrimRow);
        Assert.NotNull(fallout4Row);
        Assert.Equal(SkyrimImageSpaceNames, skyrimRow.SubItems!.Select(item => item.Name));
        Assert.Equal(Fallout4ImageSpaceNames, fallout4Row.SubItems!.Select(item => item.Name));
        Assert.Equal("0x00010007", fallout4Row.SubItems![7].Value);
        // Near miss: Skyrim's record text shows six empty optional bands.
        Assert.Contains("HighNoon = , Midnight = , EarlySunrise = ,", skyrim.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_that_is_no_weather_struct_keeps_its_route()
    {
        Assert.Null(WeatherStructRows.Row("Editor ID", "Identity", "MegatonFalloutDecay", Label, null));
        Assert.Null(WeatherStructRows.Row("Image Space Modifier", "References", 0x0006A085u, Label, null));
        Assert.Null(WeatherStructRows.Row("Colors", "General", new List<WeatherColor>(), Label, null));
        Assert.Null(WeatherStructRows.Row("Data", "General", null, Label, null));
        Assert.Null(WeatherStructRows.ItemText(new WeatherSound { SoundFormId = 0x0001_0000, Type = 2 }, Label, null));
        Assert.Null(WeatherStructRows.ItemText(0.5f, Label, null));
    }

    /// <summary>
    ///     The reflection route's struct step for every property of <paramref name="weather" />, in reflection order:
    ///     the property's label as FormatPropertyName spaces it, its category "General" (CategorizeProperty's answer
    ///     for every WeatherRecord struct field), and the row WeatherStructRows.Row gives, when it gives one.
    /// </summary>
    internal static List<EsmPropertyEntry> ReflectionRoute(WeatherRecord weather, FormIdResolver? resolver)
    {
        var rows = new List<EsmPropertyEntry>();
        foreach (var property in typeof(WeatherRecord).GetProperties())
        {
            var row = WeatherStructRows.Row(Label(property.Name), "General", property.GetValue(weather), Label,
                resolver);
            if (row != null)
            {
                rows.Add(row);
            }
        }

        return rows;
    }

    /// <summary>The sub-rows of <paramref name="row" /> as "Name|Value".</summary>
    internal static string[] Items(EsmPropertyEntry row)
    {
        return row.SubItems!.Select(item => item.Name + "|" + item.Value).ToArray();
    }

    /// <summary>EsmPropertyFormatter.FormatPropertyName's spacing (App code): a space before each capital that follows
    /// a lowercase letter, then " Id" written " ID".</summary>
    internal static string Label(string name)
    {
        var text = new StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i]) && !char.IsUpper(name[i - 1]))
            {
                text.Append(' ');
            }

            text.Append(name[i]);
        }

        return text.ToString().Replace(" Id", " ID", StringComparison.Ordinal);
    }

    private static FormIdResolver MegatonResolver()
    {
        return new FormIdResolver(
            new Dictionary<uint, string>
            {
                [MegatonFalloutDecay] = "MegatonFalloutDecay",
                [0x0006A082] = "MegatonFalloutDecaySunriseISFX",
                [0x0006A085] = "MegatonFalloutDecayDayISFX",
                [0x0006A07A] = "MegatonFalloutDecaySunsetISFX",
                [0x0006A084] = "MegatonFalloutDecayNightISFX"
            },
            []);
    }

    private static WeatherRecord ParseWeather(BethesdaGame game, bool bigEndian, byte[] data,
        params (int Band, uint FormId)[] imageSpaces)
    {
        var subrecords = new List<(string, byte[])> { ("EDID", NullTermString("MegatonFalloutDecay")) };
        subrecords.AddRange(imageSpaces.Select(entry =>
            (new string([(char)entry.Band, 'I', 'A', 'D']), FormIdBytes(entry.FormId, bigEndian))));
        subrecords.Add(("DATA", data));
        var bytes = BuildRecordBytes(MegatonFalloutDecay, "WTHR", bigEndian, [.. subrecords]);
        var record = new DetectedMainRecord("WTHR", (uint)(bytes.Length - 24), 0, MegatonFalloutDecay, 0, bigEndian);
        var context = new RecordParserContext(
            new EsmRecordScanResult { Game = game, MainRecords = [record] },
            null,
            new ByteArrayMemoryAccessor(bytes),
            bytes.Length,
            null);

        return Assert.Single(new MiscEnvironmentHandler(context).ParseWeather());
    }

    private static byte[] FormIdBytes(uint value, bool bigEndian)
    {
        var bytes = new byte[4];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        }

        return bytes;
    }
}
