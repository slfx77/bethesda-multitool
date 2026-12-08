using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

public sealed class MorrowindStarControllerTests
{
    [Theory]
    [InlineData(3.99f, 1f)]
    [InlineData(4f, 0f)]
    [InlineData(4.5f, 0.75f)]
    [InlineData(5f, 0.5f)]
    [InlineData(6f, 0f)]
    [InlineData(19f, 0f)]
    [InlineData(20f, 0.5f)]
    [InlineData(21f, 1f)]
    public void MissingKeysFollowTheOriginalClearClock(float hour, float expected)
    {
        var weather = Assert.Single(MorrowindWeatherIni.SynthesizeFromIniText("[Weather Clear]").Weathers);
        var result = AtmosphereState.Resolve(hour, weather, game: BethesdaGame.Morrowind);
        Assert.Equal(expected, result.StarsDrawAlpha, 5);
    }

    [Theory]
    [InlineData("Clear", 1f)]
    [InlineData("Cloudy", 0.85f)]
    [InlineData("Foggy", 0.30f)]
    [InlineData("Overcast", 0f)]
    [InlineData("Rain", 0f)]
    [InlineData("Thunderstorm", 0f)]
    [InlineData("Ashstorm", 0f)]
    [InlineData("Blight", 0f)]
    [InlineData("Snow", 0f)]
    [InlineData("Blizzard", 0f)]
    public void MissingGlareUsesTheOriginalWeatherConstructor(string name, float expected)
    {
        var weather = Assert.Single(MorrowindWeatherIni.SynthesizeFromIniText($"[Weather {name}]").Weathers);
        var result = AtmosphereState.Resolve(0f, weather, game: BethesdaGame.Morrowind);
        Assert.Equal(expected, result.StarsDrawAlpha, 6);
    }

    [Fact]
    public void FractionalClockAndBothWeatherGlareValuesReachTheDrawAlpha()
    {
        const string ini = """
            [Weather]
            Sunrise Time=6.75
            Sunset Time=17
            Stars Pre-Sunrise Finish=1.5
            Stars Post-Sunset Start=.25
            Stars Fading Duration=1
            [Weather Clear]
            Glare View=1
            [Weather Foggy]
            Glare View=.25
            """;
        var weathers = MorrowindWeatherIni.SynthesizeFromIniText(ini).Weathers;
        var clear = weathers.Single(w => w.EditorId == "Clear");
        var fog = weathers.Single(w => w.EditorId == "Foggy");
        var dawn = AtmosphereState.Resolve(5.75f, fog, game: BethesdaGame.Morrowind);
        var dusk = AtmosphereState.ResolveWeatherTransition(17.75f, fog, clear, 0.25f, game: BethesdaGame.Morrowind);
        Assert.Equal(0.125f, dawn.StarsDrawAlpha, 6);
        Assert.Equal(0.40625f, dusk.StarsDrawAlpha, 6);
    }
}
