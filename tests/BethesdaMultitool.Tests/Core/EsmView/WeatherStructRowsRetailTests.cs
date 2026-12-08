using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>
///     FO3-WEATHER-STRUCTS, retail (RUN_BUCKET_B=1): the installed Fallout3.esm, read as the window reads it, through
///     the reflection route's struct step (WeatherStructRowsTests.ReflectionRoute). Pinned values are independent
///     readings by FO3-WEATHER-STRUCTS/tools/read_wthr.py and read_edids.py (measure/fo3-pc.txt, imad-edids.txt):
///     MegatonFalloutDecay 0x0006A076 stores \0IAD..\3IAD = 0x0006A082, 0x0006A085, 0x0006A07A, 0x0006A084 (the four
///     MegatonFalloutDecay*ISFX modifiers) and DATA 32 2d 2d 57 40 00 00 00 00 00 ff 01 00 00 00; of the master's 27
///     weathers 17 store the four bands, 1 (UrbanOvercast01Intro01 0x00022BD5) \1IAD alone (0x0002ED22) and 9 none,
///     and none \4IAD or \5IAD.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class WeatherStructRowsRetailTests
{
    private const uint MegatonFalloutDecay = 0x0006A076;

    private const uint UrbanOvercast01Intro01 = 0x00022BD5;

    private static readonly string[] BaseBands = ["Sunrise", "Day", "Sunset", "Night"];

    private static readonly string[] DayOnly = ["Day"];

    private static readonly string[] MegatonFirstColorLines =
    [
        "Sunrise|RGB(157,172,164) #9DACA4", "Day|RGB(200,219,209) #C8DBD1", "Sunset|RGB(112,112,101) #707065",
        "Night|RGB(22,37,30) #16251E"
    ];

    private static readonly RgbSwatch?[] MegatonFirstColorSwatches =
    [
        new RgbSwatch(157, 172, 164), new RgbSwatch(200, 219, 209), new RgbSwatch(112, 112, 101),
        new RgbSwatch(22, 37, 30)
    ];

    [Fact]
    public async Task Megaton_fallout_decay_shows_its_four_image_space_bands_and_its_data_members()
    {
        var path = RealAssetPaths.Masters.Fallout3();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("Fallout3.esm"));

        // Never disposed: RealAssetEsmCache owns the result.
        var loaded = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var records = loaded.Records;
        var resolver = records.CreateResolver();
        var weather = Assert.Single(records.Weather, record => record.FormId == MegatonFalloutDecay);

        var rows = WeatherStructRowsTests.ReflectionRoute(weather, resolver);

        // Near miss, the look's 04-weather.png: "WeatherTimeBands { Sunrise = 434306, ..., HighNoon = , ... }".
        var modifiers = Assert.Single(rows, row => row.Name == "Image Space Modifiers");
        Assert.Equal(WeatherStructRowsTests.MegatonModifierRows, WeatherStructRowsTests.Items(modifiers));
        Assert.Equal(0x0006A082u, modifiers.SubItems![0].LinkedFormId);
        var data = Assert.Single(rows, row => row.Name == "Data");
        Assert.Equal(WeatherStructRowsTests.MegatonDataRows, WeatherStructRowsTests.Items(data));
        // WEATHER-PRES-1: the lightning color, DATA bytes 12 to 14 (00 00 00), is the one DATA member with a swatch.
        var lightning = Assert.Single(data.SubItems!, item => item.Swatch is not null);
        Assert.Equal("Lightning Color", lightning.Name);
        Assert.Equal(new RgbSwatch(0, 0, 0), lightning.Swatch);

        // WEATHER-PRES-1: NAM0's first color category, a line per band with its swatch. Expected bytes read
        // independently by FO3-WEATHER-STRUCTS/tools/read_wthr.py from the same master (measure/fo3-pc.txt: "NAM0
        // (160) first category, four RGBA bands: [(157, 172, 164, 0), (200, 219, 209, 0), (112, 112, 101, 0),
        // (22, 37, 30, 0)]"), the raw bytes 0 to 15 of the subrecord in file order.
        var firstColor = WeatherStructRows.ItemRow(weather.Colors[0], WeatherStructRowsTests.Label, resolver);
        Assert.NotNull(firstColor);
        Assert.True(firstColor.IsLineGroup);
        Assert.Equal(MegatonFirstColorLines, WeatherStructRowsTests.Items(firstColor));
        Assert.Equal(MegatonFirstColorSwatches, firstColor.SubItems!.Select(line => line.Swatch));

        // The census: 17 weathers show the four base bands, UrbanOvercast01Intro01 its Day alone (the reader's filled
        // zeros have no row), 9 have no row; no weather shows a fifth band.
        var bandRows = records.Weather
            .Select(record => (record.FormId, Row: WeatherStructRowsTests.ReflectionRoute(record, resolver)
                .SingleOrDefault(row => row.Name == "Image Space Modifiers")))
            .ToList();
        Assert.Equal(9, bandRows.Count(entry => entry.Row == null));
        var shown = bandRows.Where(entry => entry.Row != null).ToList();
        Assert.Equal(18, shown.Count);
        var urban = Assert.Single(shown, entry => entry.FormId == UrbanOvercast01Intro01);
        Assert.Equal(DayOnly, urban.Row!.SubItems!.Select(item => item.Name));
        Assert.All(shown.Where(entry => entry.FormId != UrbanOvercast01Intro01),
            entry => Assert.Equal(BaseBands, entry.Row!.SubItems!.Select(item => item.Name)));
    }

    /// <summary>
    ///     WEATHER-RGB-1: the fourth byte the color text leaves out is 0 in every color the master stores, NAM0's 1,080
    ///     (27 weathers, ten categories of four bands) and PNAM's 432 (four layers of four bands). Independent reading:
    ///     WEATHER-RGB-1's survey_weather_alpha.py ("Fallout3/Fallout3.esm": NAM0 1080 colors, PNAM 432, nonzero fourth
    ///     byte 0 in both). Near miss: a census of NAM0 alone (1,080 colors), which leaves the cloud colors unread.
    /// </summary>
    [Fact]
    public async Task Fallout_3_stores_zero_in_the_fourth_byte_of_every_weather_color()
    {
        var path = RealAssetPaths.Masters.Fallout3();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("Fallout3.esm"));

        // Never disposed: RealAssetEsmCache owns the result.
        var loaded = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);

        var fourthBytes = loaded.Records.Weather
            .SelectMany(record => record.Colors.Concat(record.CloudColors))
            .SelectMany(color => StoredBands(color.Bands))
            .Select(band => band.A)
            .ToList();

        Assert.Equal(1080 + 432, fourthBytes.Count);
        Assert.All(fourthBytes, fourth => Assert.Equal((byte)0, fourth));
    }

    // The bands a color stores: the four base bands, then each optional band the record stores.
    private static IEnumerable<WeatherRgba> StoredBands(WeatherTimeBands<WeatherRgba> bands)
    {
        WeatherRgba?[] optional =
        [
            bands.HighNoon, bands.Midnight, bands.EarlySunrise, bands.LateSunrise, bands.EarlySunset,
            bands.LateSunset
        ];
        return [bands.Sunrise, bands.Day, bands.Sunset, bands.Night, .. optional.OfType<WeatherRgba>()];
    }
}
