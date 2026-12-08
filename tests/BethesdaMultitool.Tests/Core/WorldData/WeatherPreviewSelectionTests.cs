using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

public sealed class WeatherPreviewSelectionTests
{
    [Theory]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Fallout4)]
    public void HighestWeightRespectsGlobalOverridesAndStableTies(BethesdaGame game)
    {
        RegionWeatherType[] entries = [new(1, 5, 0), new(2, 80, 0), new(3, 15, 0)];
        var globals = new Dictionary<uint, float>();
        Assert.Equal(2u, WeatherPreviewSelection.HighestWeightFormId(game, entries, globals));
        Assert.Equal(0u, WeatherPreviewSelection.HighestWeightFormId(game, [], globals));
        RegionWeatherType[] tie = [new(8, 50, 0), new(3, 50, 0)];
        Assert.Equal(3u, WeatherPreviewSelection.HighestWeightFormId(game, tie, globals));
        if (game == BethesdaGame.Oblivion) return;

        entries[1] = new(2, 80, 0x123);
        Assert.Null(WeatherPreviewSelection.HighestWeightFormId(game, entries, globals));
        globals[0x123] = 0.99f;
        Assert.Equal(3u, WeatherPreviewSelection.HighestWeightFormId(game, entries, globals));
        globals[0x123] = 35.5f;
        Assert.Equal(2u, WeatherPreviewSelection.HighestWeightFormId(game, entries, globals));
    }
}
