using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

public sealed class Fallout4CloudColorTests
{
    [Fact]
    public void OnlyAnAllZeroPackedTimeBandBorrowsTheOtherWeather()
    {
        var dark = new WeatherRgba(1, 0, 0, 0);
        var black = new WeatherRgba(0, 0, 0, 1);
        var blue = new WeatherRgba(0, 0, 180, 0);
        var source = new WeatherColor(new WeatherTimeBands<WeatherRgba>(default, dark, black, default)
        {
            EarlySunrise = default(WeatherRgba)
        });
        var other = new WeatherColor(new WeatherTimeBands<WeatherRgba>(blue, blue, blue, default)
        {
            EarlySunrise = dark,
            EarlySunset = blue
        });
        var filled = WeatherCloudTransitionResolver.FillEmptyCloudColorBands(source, other);
        Assert.Equal(blue, filled.Sunrise);
        Assert.Equal(dark, filled.Day);
        Assert.Equal(black, filled.Sunset);
        Assert.Equal(default(WeatherRgba), filled.Night);
        Assert.Equal(dark, filled.EarlySunrise);
        Assert.Null(filled.EarlySunset);
    }
}
