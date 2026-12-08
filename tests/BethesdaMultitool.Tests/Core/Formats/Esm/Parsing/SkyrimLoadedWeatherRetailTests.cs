using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class SkyrimLoadedWeatherRetailTests
{
    [Theory]
    [InlineData("Skyrim")]
    [InlineData("Skyrim Special Edition")]
    public async Task ShortAndFullyBlackWeatherUseTheirLoadedPalette(string product)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var esm = RealAssetPaths.SteamGameFile(product, @"Data\Skyrim.esm");
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage(product + " Skyrim.esm"));
        var parsed = await RealAssetEsmCache.LoadAsync(esm, TestContext.Current.CancellationToken);
        var cloudy = Assert.Single(parsed.Records.Weather, weather => weather.FormId == 0x2E7AB);
        Assert.Equal("TESTCloudyRain", cloudy.EditorId);
        Assert.Equal(13, cloudy.Colors.Count);
        Assert.Equal(17, cloudy.RenderColors.Count);
        Assert.Equal(new WeatherRgba(26, 58, 81, 0), cloudy.RenderColors[4].Night);
        Assert.Equal(new WeatherRgba(12, 25, 31, 0), cloudy.RenderColors[12].Night);
        Assert.Equal(new WeatherRgba(255, 255, 255, 0), cloudy.RenderColors[14].Day);
        Assert.Equal(default(WeatherRgba), cloudy.RenderColors[15].Sunset);
        var blackreach = Assert.Single(parsed.Records.Weather, weather => weather.FormId == 0x48C14);
        Assert.Equal("BlackreachWeather", blackreach.EditorId);
        Assert.Equal(default(WeatherRgba), blackreach.RenderColors[4].Day);
        Assert.Equal(Vector3.Zero, AtmosphereState.Resolve(12f, blackreach, game: BethesdaGame.Skyrim).SunColor);
    }
}
