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
}
