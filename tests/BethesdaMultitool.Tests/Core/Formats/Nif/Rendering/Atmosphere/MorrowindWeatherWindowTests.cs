using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

public sealed class MorrowindWeatherWindowTests
{
    [Fact]
    public void SeparateSkyFogAmbientAndSunWindowsReachTheResolvedAtmosphere()
    {
        // 07:00. Sky dawn is 05:30..09:00, so night -> dawn has weight 6/7.
        // Fog is 06:00..10:00 (1/2), ambient is 05:30..10:00 (2/3), sun is 06:00..08:00 (1).
        const string ini = """
            [Weather]
            Sky Pre-Sunrise Time=.5
            Sky Post-Sunrise Time=1
            Ambient Pre-Sunrise Time=.5
            [Weather Clear]
            Sky Night Color=0,0,0
            Fog Night Color=0,0,0
            Ambient Night Color=0,0,0
            Sun Night Color=0,0,0
            Sky Sunrise Color=210,0,0
            Fog Sunrise Color=210,0,0
            Ambient Sunrise Color=210,0,0
            Sun Sunrise Color=210,0,0
            """;
        var weather = Assert.Single(MorrowindWeatherIni.SynthesizeFromIniText(ini).Weathers);
        var climate = new AtmosphereState.ClimateTiming(3f, 4f, 19f, 20f);
        var state = AtmosphereState.Resolve(7f, weather, climate, game: BethesdaGame.Morrowind);

        Assert.Equal(180f / 255f, state.SkyTopColor.X, 6);
        Assert.Equal(105f / 255f, state.FogColor.X, 6);
        Assert.Equal(140f / 255f, state.AmbientColor.X, 6);
        Assert.Equal(210f / 255f, state.SunColor.X, 6);
    }

    [Theory]
    [InlineData(6f, 255, 255, 0)]
    [InlineData(7f, 255, 255, 64)]
    [InlineData(17f, 255, 255, 64)]
    [InlineData(17.5f, 222, 206, 64)]
    [InlineData(18f, 189, 157, 64)]
    [InlineData(20f, 189, 157, 0)]
    public void SunBillboardsUseTheSeparateTintClockAndGlareLimit(float hour, int green, int blue, int alpha)
    {
        const string ini = """
            [Weather]
            Sun Pre-Sunset Time=1
            [Weather Clear]
            Sun Day Color=84,24,19
            Sun Disc Sunset Color=255,189,157
            Glare View=.25
            """;
        var weather = Assert.Single(MorrowindWeatherIni.SynthesizeFromIniText(ini).Weathers);
        var state = AtmosphereState.Resolve(hour, weather, game: BethesdaGame.Morrowind);
        Assert.Equal(1f, state.SunDiscColor.X);
        Assert.Equal(green / 255f, state.SunDiscColor.Y, 6);
        Assert.Equal(blue / 255f, state.SunDiscColor.Z, 6);
        Assert.Equal(alpha / 255f, state.SunDiscDrawAlpha, 6);
        Assert.Equal(state.SunDiscColor, state.SunGlareColor);
        Assert.Equal(state.SunDiscDrawAlpha, state.SunGlareDrawAlpha);
    }

    [Fact]
    public void SunBillboardTransitionSeparatesSunsetRgbAndGlareWeights()
    {
        const string ini = """
            [Weather]
            Sun Pre-Sunset Time=1
            [Weather Clear]
            Glare View=1
            [Weather Rain]
            Sun Disc Sunset Color=55,155,255
            Clouds Maximum Percent=.5
            Glare View=0
            """;
        var weathers = MorrowindWeatherIni.SynthesizeFromIniText(ini).Weathers;
        var clear = weathers.Single(w => w.EditorId == "Clear");
        var rain = weathers.Single(w => w.EditorId == "Rain");
        var state = AtmosphereState.ResolveWeatherTransition(18f, rain, clear, .25f, game: BethesdaGame.Morrowind);
        Assert.Equal(205f / 255f, state.SunDiscColor.X, 6);
        Assert.Equal(230f / 255f, state.SunDiscColor.Y, 6);
        Assert.Equal(128f / 255f, state.SunDiscDrawAlpha, 6);
    }

    [Theory]
    [InlineData(6f, 0f)]
    [InlineData(7f, 100f)]
    [InlineData(9f, 300f)]
    [InlineData(19f, 200f)]
    [InlineData(21f, 0f)]
    public void LandFogDepthUsesItsOwnThreeHourDuration(float hour, float expected)
    {
        var weather = Assert.Single(MorrowindWeatherIni.SynthesizeFromIniText(
            "[Weather]\nFog Depth Change Speed=3\n[Weather Clear]").Weathers)
            with { FogDistances = [300f, 1000f, 0f, 1000f] };
        var state = AtmosphereState.Resolve(hour, weather, game: BethesdaGame.Morrowind);
        Assert.Equal(expected, state.FogNear, 4);
    }
}
