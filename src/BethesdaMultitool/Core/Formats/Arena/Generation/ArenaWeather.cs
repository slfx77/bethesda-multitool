namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     How Arena turns a region's weather and a location's climate into the .INF that textures a
///     city or the wilderness (0000:0F05 and 0000:0896).
/// </summary>
internal static class ArenaWeather
{
    /// <summary>Clear weather: region weather 0, weather byte 0.</summary>
    public const int Clear = 0;

    /// <summary>
    ///     The climate group DGROUP:0DA8 (0000:0F05..0000:0F2D): climates 1 and 4 give 0 (the "m"
    ///     .INF files), 3 and 5 give 4 ("d"), every other climate 8 ("t").
    /// </summary>
    public static int ClimateGroup(int climate)
    {
        return climate switch
        {
            1 or 4 => 0,
            3 or 5 => 4,
            _ => 8
        };
    }

    /// <summary>
    ///     The weather byte DGROUP:BB09 (0000:0F3F..0000:0FBF) from the region weather (DGROUP:0A5A
    ///     indexed by the weather quadrant, game state): 0 gives 0x00; 1 and 6 give 0x01; 2 and 5
    ///     give 0x81; 3 gives 0x82; 4 and 7 give 0x02; anything else 0x01. In the desert (climate 3)
    ///     0x82 and 0x02 become 0x81. The routine also takes an RNG draw (0000:0F39) that only
    ///     weather 7's fog flag reads; the weather byte does not depend on it, and it is not
    ///     modeled here.
    /// </summary>
    public static byte InfWeatherByte(int regionWeather, int climate)
    {
        var weather = (byte)(regionWeather switch
        {
            0 => 0x00,
            1 or 6 => 0x01,
            2 or 5 => 0x81,
            3 => 0x82,
            4 or 7 => 0x02,
            _ => 0x01
        });

        if (climate == 3 && weather is 0x82 or 0x02)
        {
            weather = 0x81;
        }

        return weather;
    }

    /// <summary>
    ///     The city .INF slot (0000:0896): <c>u + group</c> with <c>u = weather &amp; 0x7F</c>, except 3 when
    ///     the weather byte is 0x81 (bit 7 set and u = 1). Slots per group: clear, rain, snow, wet.
    /// </summary>
    public static int CityInfIndex(int climate, byte weatherByte)
    {
        var u = weatherByte & 0x7F;
        if ((weatherByte & 0x80) != 0 && u == 1)
        {
            u = 3;
        }

        return u + ClimateGroup(climate);
    }

    /// <summary>The wilderness .INF slot (0000:0896): <c>(group &gt;&gt; 2) * 3 + (weather &amp; 0x7F)</c>.</summary>
    public static int WildernessInfIndex(int climate, byte weatherByte)
    {
        return (ClimateGroup(climate) >> 2) * 3 + (weatherByte & 0x7F);
    }
}
