using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The ground and nature sets sub_88A68 draws for a moment (<see cref="DaggerfallRmbClimate.AtMoment" />, claim
///     surface-11): winter when the zone weather is 5, or in a winter month (months 0, 1 and 11) for climate classes 1, 3
///     and 5; else rain (ground + 2) when the weather is 4; else dry.
/// </summary>
public sealed class DaggerfallRmbClimateMomentTests
{
    /// <summary>
    ///     The verifier's 60 emulated examples (<c>verify/out/v18_sets.json</c> sets_examples of the wilderness package: every
    ///     climate 223 to 232 in month 0 and month 5 under the zone weathers 0, 4 and 5, FALL.EXE 1.07 and the 1.0 CD agreeing
    ///     on 720 of 720 states): climate, month, weather, ground set, nature set.
    /// </summary>
    public static TheoryData<int, int, byte, int, int> EmulatedExamples => new()
    {
        { 223, 0, 0, 403, 503 }, { 223, 0, 4, 403, 503 }, { 223, 0, 5, 403, 503 },
        { 223, 5, 0, 402, 502 }, { 223, 5, 4, 404, 502 }, { 223, 5, 5, 403, 503 },
        { 224, 0, 0, 2, 503 }, { 224, 0, 4, 4, 503 }, { 224, 0, 5, 3, 504 },
        { 224, 5, 0, 2, 503 }, { 224, 5, 4, 4, 503 }, { 224, 5, 5, 3, 504 },
        { 225, 0, 0, 2, 503 }, { 225, 0, 4, 4, 503 }, { 225, 0, 5, 3, 504 },
        { 225, 5, 0, 2, 503 }, { 225, 5, 4, 4, 503 }, { 225, 5, 5, 3, 504 },
        { 226, 0, 0, 103, 511 }, { 226, 0, 4, 103, 511 }, { 226, 0, 5, 103, 511 },
        { 226, 5, 0, 102, 510 }, { 226, 5, 4, 104, 510 }, { 226, 5, 5, 103, 511 },
        { 227, 0, 0, 402, 500 }, { 227, 0, 4, 404, 500 }, { 227, 0, 5, 403, 501 },
        { 227, 5, 0, 402, 500 }, { 227, 5, 4, 404, 500 }, { 227, 5, 5, 403, 501 },
        { 228, 0, 0, 403, 503 }, { 228, 0, 4, 403, 503 }, { 228, 0, 5, 403, 503 },
        { 228, 5, 0, 402, 502 }, { 228, 5, 4, 404, 502 }, { 228, 5, 5, 403, 503 },
        { 229, 0, 0, 2, 501 }, { 229, 0, 4, 4, 501 }, { 229, 0, 5, 3, 502 },
        { 229, 5, 0, 2, 501 }, { 229, 5, 4, 4, 501 }, { 229, 5, 5, 3, 502 },
        { 230, 0, 0, 303, 505 }, { 230, 0, 4, 303, 505 }, { 230, 0, 5, 303, 505 },
        { 230, 5, 0, 302, 504 }, { 230, 5, 4, 304, 504 }, { 230, 5, 5, 303, 505 },
        { 231, 0, 0, 303, 505 }, { 231, 0, 4, 303, 505 }, { 231, 0, 5, 303, 505 },
        { 231, 5, 0, 302, 504 }, { 231, 5, 4, 304, 504 }, { 231, 5, 5, 303, 505 },
        { 232, 0, 0, 303, 509 }, { 232, 0, 4, 303, 509 }, { 232, 0, 5, 303, 509 },
        { 232, 5, 0, 302, 508 }, { 232, 5, 4, 304, 508 }, { 232, 5, 5, 303, 509 }
    };

    /// <summary>
    ///     ⚑ Each of the verifier's emulated states gives FALL.EXE's two sets. ⚠ Near misses: winter for every class in a
    ///     winter month gives 224 in month 0 3 / 504 (660 of 720 states agree); rain moving the nature set too gives 231 in
    ///     month 5 under rain 304 / 506 (618 of 720); a winter month for class 3 missed for the ocean (223 indexed raw, class
    ///     0) gives 223 in month 0 402 / 502.
    /// </summary>
    /// <param name="climate">The CLIMATE.PAK value.</param>
    /// <param name="month">The month, 0 to 11.</param>
    /// <param name="weather">The zone weather byte.</param>
    /// <param name="ground">FALL.EXE's ground set.</param>
    /// <param name="nature">FALL.EXE's nature set.</param>
    [Theory]
    [MemberData(nameof(EmulatedExamples))]
    public void AtMomentFollowsSub88A68(int climate, int month, byte weather, int ground, int nature)
    {
        Assert.Equal((ground, nature), Sets(climate, month, weather));
    }

    /// <summary>
    ///     The season at months 1, 2 and 11 for the class-1 climate 226 (review WR-17: the emulated examples cover months 0
    ///     and 5 only): 103 / 511 (winter), 102 / 510 (spring), 103 / 511 (winter); the default moment, clock 523,440 (month
    ///     0), draws winter for 231 and for 224 only under snow (weather 0x85 masked to 5), rain under weather 4, and the
    ///     token <c>231-winter</c>. ⚠ Near miss: a season table that leaves month 11 in autumn gives 102 / 510 there.
    /// </summary>
    [Fact]
    public void SeasonsOfTheOtherMonths()
    {
        Assert.Equal((103, 511), Sets(226, 1, 0));
        Assert.Equal((102, 510), Sets(226, 2, 0));
        Assert.Equal((103, 511), Sets(226, 11, 0));
        Assert.Equal(DaggerfallRmbGroundVariant.Winter, DaggerfallRmbClimate.VariantAt(231, 523_440, 0));
        Assert.Equal(DaggerfallRmbGroundVariant.Dry, DaggerfallRmbClimate.VariantAt(224, 523_440, 0));
        Assert.Equal(DaggerfallRmbGroundVariant.Winter, DaggerfallRmbClimate.VariantAt(224, 523_440, 0x85));
        Assert.Equal(DaggerfallRmbGroundVariant.Rain, DaggerfallRmbClimate.VariantAt(224, 523_440, 4));
        Assert.Equal("231-winter", DaggerfallRmbClimate.AtMoment(231, 523_440, 0).Token);
    }

    private static (int Ground, int Nature) Sets(int climate, int month, byte weather)
    {
        var climateSet = DaggerfallRmbClimate.AtMoment(climate, (uint)(month * 43_200 + 720), weather);
        return (climateSet.GroundArchive, climateSet.NatureArchive);
    }
}
