using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class FalloutLoadedWeatherRetailTests
{
    [Theory]
    [InlineData("Fallout 3 goty", "Fallout3.esm", BethesdaGame.Fallout3)]
    [InlineData("Fallout New Vegas", "FalloutNV.esm", BethesdaGame.FalloutNewVegas)]
    public async Task LegacyRowsUseTheLoadedTitleBandCount(string product, string master, BethesdaGame game)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var esm = RealAssetPaths.SteamGameFile(product, Path.Combine("Data", master));
        Assert.SkipUnless(esm is not null, RealAssetPaths.SkipMessage(product + " " + master));
        var parsed = await RealAssetEsmCache.LoadAsync(esm, TestContext.Current.CancellationToken);
        var newVegas = game == BethesdaGame.FalloutNewVegas;
        var weather = Assert.Single(parsed.Records.Weather, w => w.FormId == (newVegas ? 0x92BC8u : 0x6A076u));
        Assert.Equal(newVegas ? "DLC01PittWthrFXEmit01" : "MegatonFalloutDecay", weather.EditorId);
        var day = newVegas ? new WeatherRgba(207, 186, 158, 0) : new WeatherRgba(231, 203, 184, 0);
        Assert.Equal(day, weather.Colors[4].Day);
        Assert.Null(weather.Colors[4].Bands.HighNoon);
        Assert.Equal(day, weather.RenderColors[4].Day);
        var noon = AtmosphereState.Resolve(12f, weather, game: game).SunColor;
        if (newVegas)
        {
            Assert.Equal(default(WeatherRgba), weather.RenderColors[4].Bands.HighNoon);
            Assert.Equal(Vector3.Zero, noon);
            var full = Assert.Single(parsed.Records.Weather, w => w.FormId == 0xFFC88);
            Assert.Equal(new WeatherRgba(255, 227, 170, 0), full.RenderColors[4].Bands.HighNoon);
        }
        else
        {
            Assert.Null(weather.RenderColors[4].Bands.HighNoon);
            Assert.Equal(231 / 255f, noon.X, 6);
        }
    }
}
