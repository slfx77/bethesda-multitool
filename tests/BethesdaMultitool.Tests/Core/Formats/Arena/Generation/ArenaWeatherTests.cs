using BethesdaMultitool.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>The weather byte (0000:0F05) and the .INF slot choice (0000:0896).</summary>
public sealed class ArenaWeatherTests
{
    [Theory]
    [InlineData(0, 0, 0x00)]
    [InlineData(1, 0, 0x01)]
    [InlineData(6, 0, 0x01)]
    [InlineData(2, 0, 0x81)]
    [InlineData(5, 0, 0x81)]
    [InlineData(3, 0, 0x82)]
    [InlineData(4, 0, 0x02)]
    [InlineData(7, 0, 0x02)]
    [InlineData(9, 0, 0x01)]
    [InlineData(3, 3, 0x81)]
    [InlineData(4, 3, 0x81)]
    [InlineData(2, 3, 0x81)]
    public void InfWeatherByte_FollowsTheRegionWeatherAndTheDesertRule(int regionWeather, int climate, int expected)
    {
        Assert.Equal(expected, ArenaWeather.InfWeatherByte(regionWeather, climate));
    }

    [Theory]
    [InlineData(1, 0x00, 0)]
    [InlineData(4, 0x01, 1)]
    [InlineData(3, 0x81, 7)]
    [InlineData(5, 0x82, 6)]
    [InlineData(0, 0x02, 10)]
    [InlineData(2, 0x81, 11)]
    public void CityInfIndex_IsWeatherPlusClimateGroupWith0x81AsWet(int climate, int weather, int expected)
    {
        Assert.Equal(expected, ArenaWeather.CityInfIndex(climate, (byte)weather));
    }

    [Theory]
    [InlineData(1, 0x00, 0)]
    [InlineData(5, 0x81, 4)]
    [InlineData(0, 0x82, 8)]
    public void WildernessInfIndex_IsThreePerClimateGroup(int climate, int weather, int expected)
    {
        Assert.Equal(expected, ArenaWeather.WildernessInfIndex(climate, (byte)weather));
    }
}
