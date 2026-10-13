using BethesdaMultitool.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>
///     The name generator (1194:080B) over the synthetic syllable file (<see cref="ArenaSyntheticNames" />): the RE's own
///     63 generator vectors (TestOutput/arena-building-names-re-20261012 tables/test_vectors.json, each the game's output),
///     their seeds drawing the same list indices here as on the retail file, so each expected name spells out the retail
///     name's lists and indices. The retail names themselves are checked by <see cref="ArenaBuildingNamesRetailTests" />.
/// </summary>
public sealed class ArenaNameGeneratorTests
{
    private const uint VectorSeed = 0x00110005;

    /// <summary>The verifier's near misses on the vector seed, male (race, true name, race + 1, female).</summary>
    public static TheoryData<int, string, string, string> NearMisses { get; } = new()
    {
        { 0, "[0:10][1:12] [4:7][5:7]", "[6:35][7:4][8:7][9:10]", "[2:10][3:12] [4:7][5:7]" },
        { 1, "[6:35][7:4][8:7][9:10]", "[11:10][12:12] [15:7][16:7]sen", "[6:35][7:4][8:7][9:10][10:3]" },
        { 2, "[11:10][12:12] [15:7][16:7]sen", "[17:2][18:11] [21:10][22:1]", "[13:10][14:5] [15:7][16:7]sen" },
        { 3, "[17:2][18:11] [21:10][22:1]", "[23:2][24:11] [27:10][28:1]", "[19:2][20:11] [21:10][22:1]" },
        { 4, "[23:2][24:11] [27:10][28:1]", "[29:2][30:11] [33:10][34:1]", "[25:2][26:9] [27:10][28:1]" },
        { 5, "[29:2][30:11] [33:10][34:1]", "[35:5][36:3] [39:7][40:13]", "[31:1][32:9] [33:10][34:1]" },
        { 6, "[35:5][36:3] [39:7][40:13]", "[41:10][42:12] [45:7][46:7]", "[37:5][38:14] [39:7][40:13]" },
        { 7, "[41:10][42:12] [45:7][46:7]", "[47:10][48:6][49:7]", "[43:10][44:11] [45:7][46:7]" },
    };

    [Theory]
    [InlineData(0, false, 0x00000000u, "[0:0][1:0] [4:0][5:0]")]
    [InlineData(0, false, 0x00010002u, "[0:3][1:0] [4:0][5:9]")]
    [InlineData(0, false, 0x00110005u, "[0:10][1:12] [4:7][5:7]")]
    [InlineData(0, false, 0x0005001Fu, "[0:3][1:0] [4:3][5:1]")]
    [InlineData(0, false, 0x002A0040u, "[0:0][1:6] [4:5][5:9]")]
    [InlineData(0, false, 0x7FFF1234u, "[0:11][1:6] [4:4][5:11]")]
    [InlineData(0, true, 0x00110005u, "[2:10][3:12] [4:7][5:7]")]
    [InlineData(1, false, 0x00000000u, "[6:0][7:0][8:0][9:0]")]
    [InlineData(1, false, 0x00010002u, "[6:8][7:0][8:11][9:14]")]
    [InlineData(1, false, 0x00110005u, "[6:35][7:4][8:7][9:10]")]
    [InlineData(1, false, 0x0005001Fu, "[6:34][7:1][8:8][9:7]")]
    [InlineData(1, false, 0x002A0040u, "[6:43][7:1][8:13]")]
    [InlineData(1, false, 0x7FFF1234u, "[6:7][7:3][8:9][9:5]")]
    [InlineData(1, true, 0x00110005u, "[6:35][7:4][8:7][9:10][10:3]")]
    [InlineData(2, false, 0x00000000u, "[11:0][12:0] [15:0][16:0]sen")]
    [InlineData(2, false, 0x00010002u, "[11:3][12:0] [15:0][16:9]sen")]
    [InlineData(2, false, 0x00110005u, "[11:10][12:12] [15:7][16:7]sen")]
    [InlineData(2, false, 0x0005001Fu, "[11:3][12:0] [15:3][16:1]sen")]
    [InlineData(2, false, 0x002A0040u, "[11:0][12:6] [15:5][16:9]sen")]
    [InlineData(2, false, 0x7FFF1234u, "[11:11][12:6] [15:4][16:11]sen")]
    [InlineData(2, true, 0x00110005u, "[13:10][14:5] [15:7][16:7]sen")]
    [InlineData(3, false, 0x00000000u, "[17:0][18:0] [21:0][22:0]")]
    [InlineData(3, false, 0x00010002u, "[17:11][18:9] [21:5][22:2]")]
    [InlineData(3, false, 0x00110005u, "[17:2][18:11] [21:10][22:1]")]
    [InlineData(3, false, 0x0005001Fu, "[17:4][18:11] [21:5][22:8]")]
    [InlineData(3, false, 0x002A0040u, "[17:10][18:3] [21:10][22:2]")]
    [InlineData(3, false, 0x7FFF1234u, "[17:10][18:2] [21:6][22:9]")]
    [InlineData(3, true, 0x00110005u, "[19:2][20:11] [21:10][22:1]")]
    [InlineData(4, false, 0x00000000u, "[23:0][24:0] [27:0][28:0]")]
    [InlineData(4, false, 0x00010002u, "[23:11][24:9] [27:5][28:2]")]
    [InlineData(4, false, 0x00110005u, "[23:2][24:11] [27:10][28:1]")]
    [InlineData(4, false, 0x0005001Fu, "[23:4][24:11] [27:5][28:8]")]
    [InlineData(4, false, 0x002A0040u, "[23:10][24:3] [27:10][28:2]")]
    [InlineData(4, false, 0x7FFF1234u, "[23:10][24:2] [27:6][28:9]")]
    [InlineData(4, true, 0x00110005u, "[25:2][26:9] [27:10][28:1]")]
    [InlineData(5, false, 0x00000000u, "[29:0][30:0] [33:0][34:0]")]
    [InlineData(5, false, 0x00010002u, "[29:11][30:9] [33:5][34:2]")]
    [InlineData(5, false, 0x00110005u, "[29:2][30:11] [33:10][34:1]")]
    [InlineData(5, false, 0x0005001Fu, "[29:4][30:11] [33:5][34:8]")]
    [InlineData(5, false, 0x002A0040u, "[29:10][30:3] [33:10][34:2]")]
    [InlineData(5, false, 0x7FFF1234u, "[29:10][30:2] [33:6][34:9]")]
    [InlineData(5, true, 0x00110005u, "[31:1][32:9] [33:10][34:1]")]
    [InlineData(6, false, 0x00000000u, "[35:0][36:0] [39:0][40:0]")]
    [InlineData(6, false, 0x00010002u, "[35:8][36:13] [39:11][40:5]")]
    [InlineData(6, false, 0x00110005u, "[35:5][36:3] [39:7][40:13]")]
    [InlineData(6, false, 0x0005001Fu, "[35:4][36:11] [39:8][40:8]")]
    [InlineData(6, false, 0x002A0040u, "[35:1][36:11] [39:13][40:2]")]
    [InlineData(6, false, 0x7FFF1234u, "[35:13][36:14] [39:9][40:9]")]
    [InlineData(6, true, 0x00110005u, "[37:5][38:14] [39:7][40:13]")]
    [InlineData(7, false, 0x00000000u, "[41:0][42:0] [45:0][46:0]")]
    [InlineData(7, false, 0x00010002u, "[41:3][42:0] [45:0][46:9]")]
    [InlineData(7, false, 0x00110005u, "[41:10][42:12] [45:7][46:7]")]
    [InlineData(7, false, 0x0005001Fu, "[41:3][42:0] [45:3][46:1]")]
    [InlineData(7, false, 0x002A0040u, "[41:0][42:6] [45:5][46:9]")]
    [InlineData(7, false, 0x7FFF1234u, "[41:11][42:6] [45:4][46:11]")]
    [InlineData(7, true, 0x00110005u, "[43:10][44:11] [45:7][46:7]")]
    [InlineData(8, false, 0x00000000u, "[47:0][48:0][49:0]")]
    [InlineData(8, false, 0x00010002u, "[47:13][48:5][49:22]")]
    [InlineData(8, false, 0x00110005u, "[47:10][48:6][49:7]")]
    [InlineData(8, false, 0x0005001Fu, "[47:4][49:3]")]
    [InlineData(8, false, 0x002A0040u, "[47:16][48:10][49:22]")]
    [InlineData(8, false, 0x7FFF1234u, "[47:3][48:6][49:11]")]
    [InlineData(8, true, 0x00110005u, "[47:10][48:6][49:7]")]
    public void Generate_ReproducesTheReVectors(int race, bool female, uint seed, string expected)
    {
        Assert.Equal(expected, ArenaSyntheticNames.Generator().Generate(race, female, seed));
    }

    /// <summary>
    ///     Each near miss the verifier scored (race = province + 1, the female branch for a male name) changes the name for
    ///     races 0-7, so the vectors above discriminate both: a generator off by one race or sex fails them.
    /// </summary>
    [Theory]
    [MemberData(nameof(NearMisses))]
    public void Generate_RaceAndSexChangeTheName(int race, string male, string nextRace, string female)
    {
        var names = ArenaSyntheticNames.Generator();

        Assert.Equal(male, names.Generate(race, false, VectorSeed));
        Assert.Equal(nextRace, names.Generate(race + 1, false, VectorSeed));
        Assert.Equal(female, names.Generate(race, true, VectorSeed));
        Assert.NotEqual(male, nextRace);
        Assert.NotEqual(male, female);
    }

    /// <summary>Races 8-16 share one family (1194:086E, 1194:09A3) and ignore the female flag.</summary>
    [Fact]
    public void Generate_ImperialFamily_IgnoresTheFemaleFlagAndSpansRacesEightToSixteen()
    {
        var names = ArenaSyntheticNames.Generator();

        var imperial = names.Generate(ArenaNameGenerator.FirstImperialRace, false, VectorSeed);

        Assert.Equal("[47:10][48:6][49:7]", imperial);
        Assert.Equal(imperial, names.Generate(ArenaNameGenerator.FirstImperialRace, true, VectorSeed));
        Assert.Equal(imperial, names.Generate(ArenaNameGenerator.LastImperialRace, false, VectorSeed));
    }

    /// <summary>
    ///     Race 2's suffix is the executable's word, appended after the surname: the generator holds no compiled "sen"
    ///     (the verifier's Nord-without-suffix near miss).
    /// </summary>
    [Fact]
    public void Generate_RaceTwo_AppendsTheExecutablesSuffix()
    {
        var withoutSuffix = ArenaSyntheticNames.Generator(string.Empty);
        var otherSuffix = ArenaSyntheticNames.Generator("xy");

        Assert.Equal("[11:10][12:12] [15:7][16:7]", withoutSuffix.Generate(2, false, VectorSeed));
        Assert.Equal("[11:10][12:12] [15:7][16:7]xy", otherSuffix.Generate(2, false, VectorSeed));
        Assert.Equal("[17:2][18:11] [21:10][22:1]", otherSuffix.Generate(3, false, VectorSeed));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(17)]
    public void Generate_RaceOutsideTheBuildingFamilies_IsRefused(int race)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ArenaSyntheticNames.Generator().Generate(race, false, VectorSeed));
    }

    /// <summary>
    ///     Every name starts its own generator at its own seed: the same inputs give the same name however many names were
    ///     drawn before (the game restores DGROUP:91F6 at 1194:08D8).
    /// </summary>
    [Fact]
    public void Generate_DependsOnlyOnItsInputs()
    {
        var names = ArenaSyntheticNames.Generator();
        var first = names.Generate(5, false, 0x7FFF1234);
        for (var i = 0; i < 10; i++)
        {
            _ = names.Generate(i % 9, i % 2 == 0, (uint)i * 0x10001);
        }

        Assert.Equal(first, names.Generate(5, false, 0x7FFF1234));
    }
}
