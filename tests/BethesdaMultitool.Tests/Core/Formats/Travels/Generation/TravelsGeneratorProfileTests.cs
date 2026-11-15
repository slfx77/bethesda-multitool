using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Generation;

/// <summary>
///     <see cref="TravelsGeneratorProfile" />: the three rules by which the two games' generator differs (the seed, the
///     special cell's value, the carve guard), as the written specification states them.
/// </summary>
public sealed class TravelsGeneratorProfileTests
{
    private static readonly int[] PersonMaps = [3, 12, 21, 30];
    private static readonly int[] OtherMaps = [2, 4, 11, 20, 29, 37];

    /// <summary>
    ///     The seed is the id times 8,000 (Dawnstar) or 5,000 (Stormhold), the specification's seed table. Control: a
    ///     multiplier off by one (8,001) gives 16,002 for id 2; the other game's constant.
    /// </summary>
    [Theory]
    [InlineData(2, 16_000L, 10_000L)]
    [InlineData(3, 24_000L, 15_000L)]
    [InlineData(12, 96_000L, 60_000L)]
    [InlineData(21, 168_000L, 105_000L)]
    [InlineData(30, 240_000L, 150_000L)]
    [InlineData(37, 296_000L, 185_000L)]
    public void Seed_IsTheIdTimesTheGamesConstant(int mapId, long dawnstar, long stormhold)
    {
        Assert.Equal(dawnstar, TravelsGeneratorProfile.Dawnstar.Seed(mapId));
        Assert.Equal(stormhold, TravelsGeneratorProfile.Stormhold.Seed(mapId));
    }

    /// <summary>
    ///     The product is an int product that wraps, then widened: 2 x 2,000,000,000 is 4,000,000,000 less 2^32 (worked
    ///     by hand). Control: a 64-bit product gives 4,000,000,000.
    /// </summary>
    [Fact]
    public void Seed_WrapsAsAThirtyTwoBitProduct()
    {
        var wide = TravelsGeneratorProfile.Stormhold with { SeedPerMapId = 2_000_000_000 };

        Assert.Equal(-294_967_296L, wide.Seed(2));
    }

    /// <summary>
    ///     Dawnstar's maps 3, 12, 21 and 30 take 32, every other map 8; Stormhold's every map 8. Control: Stormhold's rule
    ///     in Dawnstar.
    /// </summary>
    [Fact]
    public void SpecialCellValue_FollowsTheGame()
    {
        foreach (var id in PersonMaps)
        {
            Assert.Equal(TravelsCellBits.Person, TravelsGeneratorProfile.Dawnstar.SpecialCellValue(id));
            Assert.Equal(TravelsCellBits.Warp, TravelsGeneratorProfile.Stormhold.SpecialCellValue(id));
        }

        foreach (var id in OtherMaps)
        {
            Assert.Equal(TravelsCellBits.Warp, TravelsGeneratorProfile.Dawnstar.SpecialCellValue(id));
            Assert.Equal(TravelsCellBits.Warp, TravelsGeneratorProfile.Stormhold.SpecialCellValue(id));
        }
    }

    /// <summary>
    ///     The guard is an equality: Dawnstar keeps exactly 8 and exactly 32, Stormhold exactly 8. Control: a bit test
    ///     guards 40 and 9; the other game's guard flips 32.
    /// </summary>
    [Fact]
    public void Guards_AreEqualitiesAndDifferByGame()
    {
        var dawnstar = TravelsGeneratorProfile.Dawnstar;
        var stormhold = TravelsGeneratorProfile.Stormhold;

        Assert.False(dawnstar.Guards(TravelsCellBits.Open));
        Assert.False(dawnstar.Guards(TravelsCellBits.Rock));
        Assert.True(dawnstar.Guards(TravelsCellBits.Warp));
        Assert.True(dawnstar.Guards(TravelsCellBits.Person));
        Assert.False(dawnstar.Guards((TravelsCellBits)40));
        Assert.False(dawnstar.Guards((TravelsCellBits)9));

        Assert.False(stormhold.Guards(TravelsCellBits.Open));
        Assert.False(stormhold.Guards(TravelsCellBits.Rock));
        Assert.True(stormhold.Guards(TravelsCellBits.Warp));
        Assert.False(stormhold.Guards(TravelsCellBits.Person));
        Assert.False(stormhold.Guards((TravelsCellBits)40));
        Assert.False(stormhold.Guards((TravelsCellBits)9));
    }

    /// <summary>Each game gets its own profile; another game is refused. Control: a default profile.</summary>
    [Fact]
    public void For_GivesEachGamesProfile_AndRefusesAnotherGame()
    {
        Assert.Same(TravelsGeneratorProfile.Stormhold, TravelsGeneratorProfile.For(BethesdaGame.Stormhold));
        Assert.Same(TravelsGeneratorProfile.Dawnstar, TravelsGeneratorProfile.For(BethesdaGame.Dawnstar));
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsGeneratorProfile.For(BethesdaGame.OblivionMobile));
    }
}
