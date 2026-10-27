using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     The sky state's domain and derived values (<see cref="DaggerfallSkyState" />): the default moment (owner decision
///     O1, 2026-10-26) and the refusals of review finding F10, each beside the accepted value next to it.
/// </summary>
public sealed class DaggerfallSkyStateTests
{
    /// <summary>
    ///     ⚑ The default moment: clock 523,440 is 12:00 on 4 Morning Star 3E405, day 363, minute 720 (by day), time step 31,
    ///     the sun's quarter 2, variant 0; clear weather, no override, the full view, star seed 1; under climate 231 (class
    ///     5) it loads SKY16.DAT, and its description names owner decision O1. The new-game clock 523,530 (13:30, S29) has the
    ///     same day, step, quarter and set (D2: the same picture).
    /// </summary>
    [Fact]
    public void Recommended_IsNoonOfTheNewGameDay()
    {
        var state = DaggerfallSkyState.Recommended(231);

        Assert.Equal((523_440u, 363u, 720), (state.Clock, state.Day, state.Minute));
        Assert.Equal((true, 31, 2, 0), (state.IsDay, state.TimeStep, state.SunQuarter, state.Variant));
        Assert.Equal(((byte)0, (byte)0, (byte)0), (state.ZoneWeather, state.RegionOverride, state.NightWeather));
        Assert.Equal((DaggerfallSkyView.Full, 1u, 5, (int?)16), (state.View, state.StarSeed, state.Zone, state.SkyFileNumber));
        Assert.False(state.IsFog);
        Assert.StartsWith("12:00, 4 Morning Star 3E405 (clock 523,440, day 363), zone weather 0 (clear)", state.Describe(),
            StringComparison.Ordinal);
        Assert.Contains("owner decision O1, 2026-10-26", state.Describe(), StringComparison.Ordinal);
        Assert.Equal(DaggerfallSkyState.RecommendedProvenance, state.Provenance);

        var newGame = new DaggerfallSkyState(DaggerfallGameTime.ClassicStartMinutes, 231, 0, 0, DaggerfallSkyView.Full, 1);
        Assert.Equal((363u, 31, 2, (int?)16), (newGame.Day, newGame.TimeStep, newGame.SunQuarter, newGame.SkyFileNumber));
        Assert.Equal("a stated sky state", newGame.Provenance);
    }

    /// <summary>
    ///     ⚑ A clock of 2^31 minutes or more is refused (V3: FALL.EXE's loader divides it as a negative number and loads
    ///     time step 0 at any hour; owner call O10); 2^31 - 1 is accepted.
    /// </summary>
    [Fact]
    public void Clock_IsBelowTwoToThe31()
    {
        var last = new DaggerfallSkyState(int.MaxValue, 231, 0, 0, DaggerfallSkyView.Full, 1);

        Assert.Equal((uint)int.MaxValue, last.Clock);
        Assert.Equal(DaggerfallSkyRules.MaximumClock, last.Clock);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new DaggerfallSkyState(1u << 31, 231, 0, 0, DaggerfallSkyView.Full, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new DaggerfallSkyState(uint.MaxValue, 231, 0, 0, DaggerfallSkyView.Full, 1));
    }

    /// <summary>
    ///     ⚑ A climate is 223 to 232: 222 and 233 are refused, and 223, the ocean, is accepted as class 3 (FALL.EXE stores
    ///     228 for it), whose clear set on day 363 is the swamp's SKY24. ⛔ Near miss: 223 indexed raw would be the desert's
    ///     class 0 and SKY08.
    /// </summary>
    [Fact]
    public void Climate_Is223To232_TheOceanClassThree()
    {
        var ocean = DaggerfallSkyState.Recommended(223);

        Assert.Equal((3, (int?)24), (ocean.Zone, ocean.SkyFileNumber));
        Assert.NotEqual((int?)8, ocean.SkyFileNumber);
        Assert.Equal(DaggerfallSkyState.Recommended(228).SkyFileNumber, ocean.SkyFileNumber);
        Assert.Throws<ArgumentOutOfRangeException>(() => DaggerfallSkyState.Recommended(222));
        Assert.Throws<ArgumentOutOfRangeException>(() => DaggerfallSkyState.Recommended(233));
    }

    /// <summary>
    ///     ⚑ A weather is one FALL.EXE writes or reads safely: 7 and 0x7F are refused; 0x84 (rain with fog) is accepted as
    ///     fog, which loads no set; an override replaces the night test's weather by its value minus 1 (8-bit: an override
    ///     of 1 is clear, 5 is rain), and an override of 0 keeps the zone's.
    /// </summary>
    [Fact]
    public void Weather_IsValid_FogLoadsNoSet_OverrideMinusOne()
    {
        var fog = new DaggerfallSkyState(523_440, 231, 0x84, 0, DaggerfallSkyView.Full, 1);

        Assert.True(fog.IsFog);
        Assert.Null(fog.SkyFileNumber);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new DaggerfallSkyState(523_440, 231, 7, 0, DaggerfallSkyView.Full, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new DaggerfallSkyState(523_440, 231, 0x7F, 0, DaggerfallSkyView.Full, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new DaggerfallSkyState(523_440, 231, 0, 0, (DaggerfallSkyView)7, 1));
        Assert.Equal((byte)4, new DaggerfallSkyState(523_920, 231, 0, 5, DaggerfallSkyView.Full, 1).NightWeather);
        Assert.Equal((byte)0, new DaggerfallSkyState(523_920, 231, 4, 1, DaggerfallSkyView.Full, 1).NightWeather);
        Assert.Equal((byte)4, new DaggerfallSkyState(523_920, 231, 4, 0, DaggerfallSkyView.Full, 1).NightWeather);
    }
}
