using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

public sealed class OblivionDirectLightTests
{
    [Fact]
    public void ClearNightAppliesTheSunlightBandEvenWhenTheDiscIsHidden()
    {
        // Both retail masters, Clear (0x38EEE), NAM0 row four, sunrise/day/sunset/night.
        var sunlight = new WeatherColor(new WeatherRgba(255, 162, 85, 0), new WeatherRgba(255, 241, 223, 0),
            new WeatherRgba(247, 98, 9, 0), new WeatherRgba(75, 94, 137, 0));
        var black = new WeatherRgba(0, 0, 0, 0);
        var other = new WeatherColor(black, black, black, black);
        var weather = new WeatherRecord { Colors = [other, other, other, other, sunlight] };

        var night = AtmosphereState.Resolve(0f, weather, game: BethesdaGame.Oblivion);
        Assert.Equal(0f, night.SunIntensity);
        Assert.Equal(75f / 255f, night.SunColor.X, 6);
        Assert.Equal(94f / 255f, night.SunColor.Y, 6);
        Assert.Equal(137f / 255f, night.SunColor.Z, 6);
        var daylight = AtmosphereState.Resolve(12f, weather, game: BethesdaGame.Oblivion);
        Assert.Equal(241f / 255f, daylight.SunColor.Y, 6);
        Assert.Equal(Vector3.Zero, AtmosphereState.Resolve(0f, weather,
            game: BethesdaGame.Oblivion, lightingEnabled: false).SunColor);
    }

    [Fact]
    public void WeatherWithoutNam0RetainsItsConstructedBlackSunlight()
    {
        Assert.Equal(Vector3.Zero,
            AtmosphereState.Resolve(12f, new WeatherRecord(), game: BethesdaGame.Oblivion).SunColor);
        Assert.NotEqual(Vector3.Zero, AtmosphereState.Resolve(12f, game: BethesdaGame.Oblivion).SunColor);
    }
}
