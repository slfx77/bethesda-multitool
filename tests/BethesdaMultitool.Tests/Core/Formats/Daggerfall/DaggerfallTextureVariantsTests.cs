using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     <see cref="DaggerfallTextureVariants" />, FALL.EXE's model texture remap (B5: sub_145CD, sub_1478f), against values
///     worked out here from the verified report: the five words of Privateer's Hold's table from Watcom's rand restated in
///     this file, the climate class (not the climate index) choosing the base, the ocean read as 228, the stale climate 227,
///     and sub_145CD's three environments on hand-computed vectors.
/// </summary>
public sealed class DaggerfallTextureVariantsTests
{
    /// <summary>
    ///     Privateer's Hold (location id 50050 = 0xC382, climate 231, class 5, digit d = 0x17CA0A[5] = 0, base 19): Watcom's
    ///     rand seeded with 0xC382 draws 29809, 1548, 11675, 10363 and 3991 (restated below), so r = 4, 3, 0, 3, 1 and the
    ///     words are 23, 22, 19, 22, 20, the words the capture holds. The near miss that indexes 0x17CA0A by the climate index
    ///     (7, digit 3, base 419) gives 423, 422, 419, 422, 420 and must differ.
    /// </summary>
    [Fact]
    public void DungeonTable_IsTheGamesRand_SeededByTheLocation()
    {
        Assert.Equal([29809, 1548, 11675, 10363, 3991], WatcomRand(0xC382, 5));
        Assert.Equal([23, 22, 19, 22, 20], DaggerfallTextureVariants.DungeonTable(231, 50050));
        int[] nearMiss = [423, 422, 419, 422, 420];
        Assert.Equal(nearMiss, Table(0xC382, 419));
        Assert.NotEqual(nearMiss, DaggerfallTextureVariants.DungeonTable(231, 50050));
    }

    /// <summary>
    ///     The class chooses the base: 223 (the ocean, read as 228, class 3) and 228 take d = 4, base 119 (the word one past
    ///     the four-word table); 229 (class 4) likewise; 224 to 226 and 230 to 232 take base 19; 227 (class 2, digit 1)
    ///     keeps the previous dungeon's table, so no table is given. Location 7 worked out here: base 119 gives 123, 120,
    ///     122, 123, 120 and base 19 gives 23, 20, 22, 23, 20 (the investigator's raw-223 reading, class 0, base 19).
    /// </summary>
    [Fact]
    public void DungeonTable_TakesItsBaseFromTheClimateClass()
    {
        int[] base119 = [123, 120, 122, 123, 120];
        int[] base19 = [23, 20, 22, 23, 20];
        Assert.Equal(base119, Table(7, 119));
        Assert.Equal(base19, Table(7, 19));
        foreach (var climate in new[] { 223, 228, 229 })
        {
            Assert.Equal(base119, DaggerfallTextureVariants.DungeonTable(climate, 7));
        }

        foreach (var climate in new[] { 224, 225, 226, 230, 231, 232 })
        {
            Assert.Equal(base19, DaggerfallTextureVariants.DungeonTable(climate, 7));
        }

        Assert.Null(DaggerfallTextureVariants.DungeonTable(227, 7));
    }

    /// <summary>The digit and class tables for 223 to 232 (the ocean as 228), restated from the report.</summary>
    [Fact]
    public void DigitsAndClasses_AreTheEnginesTables()
    {
        int[] digits = [4, 0, 0, 1, 4, 4, 0, 3, 3, 3];
        int[] classes = [3, 0, 0, 1, 2, 3, 4, 5, 5, 5];
        for (var climate = 223; climate <= 232; climate++)
        {
            Assert.Equal((digits[climate - 223], classes[climate - 223]),
                (DaggerfallTextureVariants.DigitOf(climate), DaggerfallTextureVariants.ClassOf(climate)));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => DaggerfallTextureVariants.DigitOf(222));
        Assert.Throws<ArgumentOutOfRangeException>(() => DaggerfallTextureVariants.DigitOf(233));
    }

    /// <summary>
    ///     sub_145CD in an exterior (s = set % 100; the set {2, 7, 9, 12, 14, 17, 26, 35, 38, 42, 58, 61, 64, 69, 74}):
    ///     digit x 100 + s, plus 1 under weather 5 except for 74, which keeps records above 2; Daggerfall city's climate 231
    ///     has digit 3 (112 -> 312, 169 -> 369, 69 -> 369 as captured), 224 digit 0, the ocean 223 digit 4.
    /// </summary>
    [Theory]
    [InlineData(231, 0, 112, 0, 312)]
    [InlineData(231, 0, 114, 0, 314)]
    [InlineData(231, 0, 169, 0, 369)]
    [InlineData(231, 0, 69, 0, 369)]
    [InlineData(231, 0, 2, 0, 302)]
    [InlineData(231, 0, 302, 0, 302)]
    [InlineData(231, 0, 74, 0, 374)]
    [InlineData(231, 0, 174, 2, 374)]
    [InlineData(231, 0, 74, 3, 74)]
    [InlineData(231, 0, 121, 0, 121)]
    [InlineData(231, 0, 0, 5, 0)]
    [InlineData(231, 0, 1, 5, 1)]
    [InlineData(231, 5, 112, 0, 313)]
    [InlineData(231, 5, 74, 0, 374)]
    [InlineData(231, 4, 112, 0, 312)]
    [InlineData(224, 0, 112, 0, 12)]
    [InlineData(224, 0, 312, 0, 12)]
    [InlineData(223, 0, 112, 0, 412)]
    public void Exterior_FollowsSub145Cd(int climate, int weather, int archive, int record, int expected)
    {
        Assert.Equal(expected,
            DaggerfallTextureVariants.Exterior(climate, weather, "test").Archive(archive, record));
    }

    /// <summary>
    ///     sub_145CD in an interior (the set {11, 16, 19, 20, 22, 23, 24, 28, 37, 40, 44, 60, 63, 66, 74}): digit x 100 + s
    ///     with no weather term; 112 (s = 12) is an exterior set and is kept.
    /// </summary>
    [Theory]
    [InlineData(111, 0, 311)]
    [InlineData(160, 0, 360)]
    [InlineData(112, 0, 112)]
    [InlineData(74, 1, 374)]
    [InlineData(74, 3, 74)]
    public void Interior_FollowsSub145Cd(int archive, int record, int expected)
    {
        Assert.Equal(expected, DaggerfallTextureVariants.Interior(231, "test").Archive(archive, record));
    }

    /// <summary>
    ///     sub_145CD in a dungeon: the five sets 119, 120, 122, 123 and 124 (exactly, not modulo 100) take the table's words;
    ///     168 (exactly) becomes digit x 100 + 68; s = 74 becomes digit x 100 + 74 up to record 2; anything else is kept.
    ///     Privateer's Hold (231, its table): the walls 120, 122 and 124 draw 22, 19 and 20, as captured.
    /// </summary>
    [Theory]
    [InlineData(119, 0, 23)]
    [InlineData(120, 3, 22)]
    [InlineData(122, 0, 19)]
    [InlineData(123, 0, 22)]
    [InlineData(124, 0, 20)]
    [InlineData(121, 0, 121)]
    [InlineData(219, 0, 219)]
    [InlineData(168, 0, 368)]
    [InlineData(268, 0, 268)]
    [InlineData(74, 0, 374)]
    [InlineData(374, 5, 374)]
    [InlineData(2, 0, 2)]
    [InlineData(112, 0, 112)]
    public void Dungeon_FollowsSub145Cd(int archive, int record, int expected)
    {
        var privateersHold = DaggerfallTextureVariants.Dungeon(231, DaggerfallTextureVariants.DungeonTable(231, 50050)!,
            "test");
        Assert.Equal(expected, privateersHold.Archive(archive, record));
    }

    /// <summary>
    ///     A block read alone keeps the sets 119 to 124 (the game-start table) and still draws 74 and 168 from digit 3; the
    ///     exterior default draws 112 from 312; a dungeon context needs five words.
    /// </summary>
    [Fact]
    public void Defaults_AndValidation()
    {
        Assert.Equal([119, 120, 122, 123, 124], DaggerfallTextureVariants.GameStartTable);
        var alone = DaggerfallTextureVariants.DungeonBlockAlone;
        Assert.Equal((120, 368, 374), (alone.Archive(120, 0), alone.Archive(168, 0), alone.Archive(74, 2)));
        Assert.Equal((DaggerfallTextureEnvironment.Dungeon, 231, 3), (alone.Environment, alone.Climate, alone.Digit));
        Assert.Equal(312, DaggerfallTextureVariants.ExteriorDefault.Archive(112, 0));
        Assert.Throws<ArgumentException>(() => DaggerfallTextureVariants.Dungeon(231, [19, 20, 21, 22], "test"));
        Assert.Throws<ArgumentOutOfRangeException>(() => DaggerfallTextureVariants.Exterior(231, 256, "test"));
    }

    /// <summary>Watcom's rand, restated: s = s x 0x41C64E6D + 0x3039, the draw (s &gt;&gt; 16) &amp; 0x7FFF.</summary>
    private static int[] WatcomRand(uint seed, int count)
    {
        var draws = new int[count];
        var state = seed;
        for (var k = 0; k < count; k++)
        {
            state = unchecked(state * 0x41C64E6Du + 0x3039u);
            draws[k] = (int)((state >> 16) & 0x7FFF);
        }

        return draws;
    }

    /// <summary>sub_1478f's five words for a seed and a base, restated: r = rand() % 5, 2 read as 4, r + base.</summary>
    private static int[] Table(uint seed, int wordBase)
    {
        return WatcomRand(seed, 5).Select(draw => (draw % 5 == 2 ? 4 : draw % 5) + wordBase).ToArray();
    }
}
