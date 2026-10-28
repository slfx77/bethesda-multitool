using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>The state an Arena exterior's background is drawn from (<see cref="ArenaSkyState" />).</summary>
public sealed class ArenaSkyStateTests
{
    /// <summary>
    ///     The default moment (owner decision O1, 2026-10-27) carries the record's latitude word, climate, province, point
    ///     and +0x34 seed at the new game's minute 346,320 in clear weather. Built from the synthetic executable's record of
    ///     province 8 local 0 ("Hub"), whose +0x34 word is gy x 8. ⛔ Near miss: the seed taken from the record's first
    ///     dword (the wilderness seed, the name's bytes) instead of +0x34.
    /// </summary>
    [Fact]
    public void Recommended_ReadsTheLocationRecord()
    {
        var tables = ArenaGenerationTables.Read(ArenaSyntheticExecutable.CreateLoadImage());
        var cityData = ArenaCityDataFile.Parse(ArenaSyntheticExecutable.CreateCityData(), "CITYDATA.00");
        var record = ArenaLocationRecord.Build(tables, cityData, ArenaSyntheticExecutable.CreateTerrain(), 8, 0);

        var state = ArenaSkyState.Recommended(record);

        Assert.Equal(ArenaSkyRules.NewGameMinutes, state.Minutes);
        Assert.Equal((0x200, 16, 128), (state.Ccfe, state.Date, state.Window));
        Assert.Equal((byte)0, state.Weather);
        Assert.False(state.Fog);
        Assert.True(state.IsClear && state.IsSunUp && !state.IsFogBand);
        Assert.Equal((record.SkyWord, record.Climate, 8, record.X, record.Y),
            (state.SkyWord, state.Climate, state.Province, state.LocalX, state.LocalY));
        Assert.Equal(8, record.Province);
        Assert.Equal(ArenaWildernessDungeonSeed.CityWord(record), state.Seed);
        Assert.NotEqual(record.WildernessSeed, state.Seed);
        Assert.Equal(ArenaSkyState.RecommendedProvenance, state.Provenance);
    }

    /// <summary>
    ///     The constructor refuses what the game never holds or BMT does not draw: a weather byte the roll never writes (3),
    ///     the fog flag with clear weather (review R-26), fog outside full day (review R-3: 17:55, where the remaps read
    ///     FOG.LGT), a latitude word past 511, climate 8, province 9 and a point past 16 bits. Fog by full day and every
    ///     weather byte without fog are accepted. ⛔ Near miss: accepting fog at dusk would draw NORMAL.LGT's water where the
    ///     game remaps through FOG.LGT.
    /// </summary>
    [Fact]
    public void Constructor_RefusesStatesTheGameNeverHolds()
    {
        const uint noon = ArenaSkyRules.NewGameMinutes;
        Assert.Throws<ArgumentOutOfRangeException>(() => new ArenaSkyState(noon, 3, false, 0, 1, 0, 40, 40, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ArenaSkyState(noon, 0, true, 0, 1, 0, 40, 40, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ArenaSkyState(noon + 355, 1, true, 0, 1, 0, 40, 40, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ArenaSkyState(noon + 630, 1, true, 0, 1, 0, 40, 40, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ArenaSkyState(noon, 0, false, 512, 1, 0, 40, 40, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ArenaSkyState(noon, 0, false, 0, 8, 0, 40, 40, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ArenaSkyState(noon, 0, false, 0, 1, 9, 40, 40, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ArenaSkyState(noon, 0, false, 0, 1, 0, 65_536, 40, 1));

        Assert.True(new ArenaSkyState(noon, 1, true, 0, 1, 0, 40, 40, 1).IsFogBand);
        foreach (var weather in new byte[] { 0, 1, 2, 0x81, 0x82 })
        {
            Assert.False(new ArenaSkyState(noon + 355, weather, false, 0, 1, 0, 40, 40, 1).IsFogBand);
        }
    }

    /// <summary>
    ///     The description names the moment (ACD.EXE's own text at the new game's minute, the clock otherwise), the weather,
    ///     the latitude word with the noon sun read as a signed 9-bit value (review R-17: Senchal's 438 leans south), and the
    ///     provenance. ⛔ Near miss: the unsigned reading gives Senchal's noon sun -227 degrees.
    /// </summary>
    [Fact]
    public void Describe_NamesTheMomentAndTheSun()
    {
        var senchal = new ArenaSkyState(ArenaSkyRules.NewGameMinutes, 0, false, 438, 2, 6, 275, 188, 0x049E0414);
        var dusk = new ArenaSkyState(ArenaSkyRules.NewGameMinutes + 355, 0x81, false, 76, 4, 2, 112, 8, 0x01200030);

        var text = senchal.Describe();

        Assert.Contains("12:00 on Tirdas, 1st of Hearthfire in the year 3E 389 (minute 346,320, CCFE 0x200, date 16)", text,
            StringComparison.Ordinal);
        Assert.Contains("latitude word 438 (noon sun 47.1 degrees up, south)", text, StringComparison.Ordinal);
        Assert.Contains("seed 0x049E0414 (a stated sky state)", text, StringComparison.Ordinal);
        Assert.Contains("17:55 of day 240 (minute 346,675, CCFE 0x2FC, date 16), rain weather (BB09 0x81), no fog",
            dusk.Describe(), StringComparison.Ordinal);
    }
}
