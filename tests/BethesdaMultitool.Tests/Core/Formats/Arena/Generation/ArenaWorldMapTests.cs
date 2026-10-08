using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>
///     The world-map arithmetic of 1194:3183, 1194:3E7C, 1194:3E9E and the header-shifted climate
///     read of 1194:3D91 / 1194:3DF2, on synthetic inputs.
/// </summary>
public sealed class ArenaWorldMapTests
{
    /// <summary>Synthetic climate values, water last.</summary>
    private static readonly byte[] Climates = [10, 11, 12, 13, 14, 15, 16];

    private const int Header = 12;

    private static byte[] Terrain(byte fill)
    {
        var file = new byte[Header + ArenaWorldMap.MapWidth * ArenaWorldMap.MapHeight];
        Array.Fill(file, fill);
        return file;
    }

    [Fact]
    public void ToGlobal_ScalesByIntegerPercentagesOfTheProvinceRectangle()
    {
        // 83 * 100 / 320 = 25 and 61 * 100 / 200 = 30: (150 * 25 / 100 + 41, 46 * 30 / 100 + 26).
        var province = new ArenaProvince("P", 0, 41, 26, 83, 61, []);

        Assert.Equal((78, 39), ArenaWorldMap.ToGlobal(150, 46, province));
    }

    [Theory]
    [InlineData(2, 159, 99, 8)]
    [InlineData(2, 160, 99, 9)]
    [InlineData(2, 159, 100, 10)]
    [InlineData(2, 160, 100, 11)]
    public void WeatherQuadrant_SplitsTheProvinceScreenAt160And100(int province, int x, int y, int expected)
    {
        Assert.Equal(expected, ArenaWorldMap.WeatherQuadrant(province, x, y));
    }

    [Theory]
    [InlineData(30, 70)]
    [InlineData(100, 0)]
    [InlineData(700, 424)]
    public void SkyWord_Is612MinusGlobalYMasked(int globalY, int expected)
    {
        Assert.Equal(expected, ArenaWorldMap.SkyWord(globalY));
    }

    [Fact]
    public void LookupClimate_ReadsAtTheFileOffsetWithoutSkippingTheHeader()
    {
        const int gx = 37;
        const int gy = 21;
        var terrain = Terrain(Climates[0]);
        terrain[gy * 320 + gx] = Climates[2];
        terrain[Header + gy * 320 + gx] = Climates[3];

        // The game seeks to gy * 320 + gx in the FILE: climate 2. A reader that skipped the
        // 12-byte header would answer 3.
        Assert.Equal(new ArenaClimateResult(2, 0), ArenaWorldMap.LookupClimate(gx, gy, terrain, Climates));
    }

    [Fact]
    public void LookupClimate_WaterSearchesRingsInTheGamesOrder()
    {
        const int gx = 100;
        const int gy = 100;
        var at = gy * 320 + gx;
        var terrain = Terrain(Climates[6]);
        terrain[at - 1] = Climates[5];
        terrain[at + 1] = Climates[4];
        terrain[at - 320] = Climates[3];

        // Ring 1 tests +320 (water), then -320 (climate 3) before +1 and -1.
        Assert.Equal(new ArenaClimateResult(3, 1), ArenaWorldMap.LookupClimate(gx, gy, terrain, Climates));

        terrain[at - 320] = Climates[6];
        Assert.Equal(new ArenaClimateResult(4, 1), ArenaWorldMap.LookupClimate(gx, gy, terrain, Climates));

        terrain[at + 1] = Climates[6];
        terrain[at - 1] = Climates[6];
        terrain[at + 640] = Climates[1];
        Assert.Equal(new ArenaClimateResult(1, 2), ArenaWorldMap.LookupClimate(gx, gy, terrain, Climates));
    }

    [Fact]
    public void LookupClimate_UnlistedValue_IsClimateSeven()
    {
        var terrain = Terrain(0xEE);

        Assert.Equal(ArenaWorldMap.UnlistedClimate, ArenaWorldMap.LookupClimate(5, 5, terrain, Climates).Climate);
    }

    [Fact]
    public void LookupClimate_ReadPastTheFile_IsRefused()
    {
        var terrain = new byte[100];

        Assert.Throws<InvalidDataException>(() => ArenaWorldMap.LookupClimate(5, 5, terrain, Climates));
    }
}
