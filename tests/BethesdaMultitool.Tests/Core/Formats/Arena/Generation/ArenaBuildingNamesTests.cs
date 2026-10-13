using BethesdaMultitool.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>
///     The equipment store names (1194:E626 with the expander 2DA2:000A) and the wilderness tavern and temple names
///     (2DA2:094F, 2DA2:0D8C) over the synthetic syllable file and pools (<see cref="ArenaSyntheticNames" />), with the RE's
///     own vectors: the stores of rules_for_bmt_v107.txt (the verifier's) with each near miss the RE scored, the wilderness
///     cells and the window (31, 31) doors of the same file, every index from the game's output. The retail names are
///     checked by <see cref="ArenaBuildingNamesRetailTests" />.
/// </summary>
public sealed class ArenaBuildingNamesTests
{
    /// <summary>The synthetic <c>%ct</c> words, city type first (made up; the retail list is lower case too).</summary>
    private static readonly string[] CityTypeWords = ["metro", "burg", "hamlet", "hamlet", "crypt"];

    /// <summary>The RE's own seeds: Thorkan Park's (7, 31) <c>%ef</c> and Riverbridge's (73, 38) <c>%n</c>, words swapped.</summary>
    [Fact]
    public void Seeds_SwapTheCoordinateWordsBetweenTheTwoNameTokens()
    {
        Assert.Equal(0x001F0007u, ArenaBuildingNames.FirstNameSeed(7, 31));
        Assert.Equal(0x0007001Fu, ArenaBuildingNames.FullNameSeed(7, 31));
        Assert.Equal(0x00490026u, ArenaBuildingNames.FullNameSeed(73, 38));
        Assert.Equal(0x001D001Fu, ArenaBuildingNames.WildernessSeed(31, 29));
    }

    /// <summary>
    ///     The RE's store vectors (race = province, the record's cell and draws, the city type), each name spelling out the
    ///     lists and indices of the game's: Thorkan Park (7, 31) is "Theodane's General Accouterments" on the retail file,
    ///     (14, 54) "Peryval Woodston's Gear Store", Camlorn (65, 30) "The city-state Equipment Store", Eagle Moor
    ///     "The town Tool Store", Sentinel (51, 113) the one-word "Lar's Weaponry Store", Riften the race-2 suffix inside
    ///     a <c>%n</c> name, the Imperial City the race-8 family.
    /// </summary>
    [Theory]
    [InlineData(0, 7, 31, 15, 6, 2, "[0:0][1:9]'s E15 S6")]
    [InlineData(0, 14, 54, 1, 1, 2, "[0:3][1:3] [4:1][5:7]'s E1 S1")]
    [InlineData(0, 65, 30, 2, 2, 0, "The metro E2 S2")]
    [InlineData(3, 21, 26, 2, 5, 1, "The burg E2 S5")]
    [InlineData(3, 73, 38, 1, 2, 2, "[17:11][18:6] [21:11][22:6]'s E1 S2")]
    [InlineData(1, 51, 113, 1, 4, 0, "[6:26][7:0][8:10]'s E1 S4")]
    [InlineData(1, 56, 16, 18, 1, 0, "[6:41][7:3][8:14][9:17]'s E18 S1")]
    [InlineData(2, 46, 25, 15, 8, 0, "[11:3][12:0]'s E15 S8")]
    [InlineData(2, 39, 55, 1, 2, 0, "[11:2][12:11] [15:12][16:0]sen's E1 S2")]
    [InlineData(7, 74, 78, 8, 3, 0, "[41:6][42:9]'s E8 S3")]
    [InlineData(0, 106, 5, 1, 3, 0, "[0:11][1:9] [4:12][5:0]'s E1 S3")]
    [InlineData(8, 109, 46, 19, 8, 0, "[47:1][48:0][49:8]'s E19 S8")]
    [InlineData(8, 22, 77, 2, 7, 0, "The metro E2 S7")]
    public void EquipmentName_ReproducesTheReStoreVectors(int race, int column, int row, int first, int second, int cityType,
        string expected)
    {
        Assert.Equal(expected, Store(race, column, row, first, second, cityType));
    }

    /// <summary>
    ///     Each near miss the RE scored, where it changes the vector: the <c>%ef</c> or <c>%n</c> seed with its words
    ///     swapped ("Bedyn's", "Rodard Greensmith's" on the retail file), the female branch ("Morgyn's"), <c>%ef</c> not cut
    ///     at the space ("Theodane Gaerhart's"), the stale (0, 0) coordinates <c>%en</c> would read ("Theodore's"), and
    ///     race 0 for another province ("Bedistair's" for the Imperial store). The true rule gives none of them.
    /// </summary>
    [Theory]
    [InlineData(0, 7, 31, 15, 6, 2, "[0:2][1:7]'s E15 S6", "swap")]
    [InlineData(0, 7, 31, 15, 6, 2, "[2:0][3:9]'s E15 S6", "female")]
    [InlineData(0, 7, 31, 15, 6, 2, "[0:0][1:9] [4:6][5:5]'s E15 S6", "no cut")]
    [InlineData(0, 7, 31, 15, 6, 2, "[0:0][1:0]'s E15 S6", "stale")]
    [InlineData(0, 14, 54, 1, 1, 2, "[0:4][1:6] [4:5][5:9]'s E1 S1", "swap")]
    [InlineData(3, 73, 38, 1, 2, 2, "[17:7][18:2] [21:10][22:9]'s E1 S2", "swap")]
    [InlineData(1, 51, 113, 1, 4, 0, "[6:36][7:0][8:13][9:1]'s E1 S4", "swap")]
    [InlineData(1, 56, 16, 18, 1, 0, "[6:31][7:1][8:8]'s E18 S1", "swap")]
    [InlineData(1, 56, 16, 18, 1, 0, "[6:41][7:3][8:14][9:17][10:1]'s E18 S1", "female")]
    [InlineData(1, 56, 16, 18, 1, 0, "[6:0][7:0][8:0][9:0]'s E18 S1", "stale")]
    [InlineData(1, 56, 16, 18, 1, 0, "[0:12][1:0]'s E18 S1", "race 0")]
    [InlineData(2, 46, 25, 15, 8, 0, "[11:11][12:8]'s E15 S8", "swap")]
    [InlineData(2, 46, 25, 15, 8, 0, "[13:3][14:0]'s E15 S8", "female")]
    [InlineData(2, 46, 25, 15, 8, 0, "[11:3][12:0] [15:11][16:6]sen's E15 S8", "no cut")]
    [InlineData(2, 46, 25, 15, 8, 0, "[11:0][12:0]'s E15 S8", "stale")]
    [InlineData(2, 46, 25, 15, 8, 0, "[0:3][1:0]'s E15 S8", "race 0")]
    [InlineData(2, 39, 55, 1, 2, 0, "[11:5][12:10] [15:7][16:8]sen's E1 S2", "swap")]
    [InlineData(7, 74, 78, 8, 3, 0, "[41:2][42:1]'s E8 S3", "swap")]
    [InlineData(7, 74, 78, 8, 3, 0, "[43:6][44:4]'s E8 S3", "female")]
    [InlineData(7, 74, 78, 8, 3, 0, "[41:6][42:9] [45:2][46:0]'s E8 S3", "no cut")]
    [InlineData(7, 74, 78, 8, 3, 0, "[41:0][42:0]'s E8 S3", "stale")]
    [InlineData(7, 74, 78, 8, 3, 0, "[0:6][1:9]'s E8 S3", "race 0")]
    [InlineData(0, 106, 5, 1, 3, 0, "[0:1][1:8] [4:12][5:7]'s E1 S3", "swap")]
    [InlineData(8, 109, 46, 19, 8, 0, "[47:19][48:2][49:9]'s E19 S8", "swap")]
    [InlineData(8, 109, 46, 19, 8, 0, "[47:0][48:0][49:0]'s E19 S8", "stale")]
    [InlineData(8, 109, 46, 19, 8, 0, "[0:2][1:10]'s E19 S8", "race 0")]
    public void EquipmentName_DiffersFromEachNearMiss(int race, int column, int row, int first, int second, int cityType,
        string nearMiss, string rule)
    {
        Assert.False(string.Equals(nearMiss, Store(race, column, row, first, second, cityType), StringComparison.Ordinal),
            $"The {rule} near miss reproduced the store name.");
    }

    /// <summary>
    ///     The expander's token reading (3276:7686): <c>%n</c> is a token only when no letter a-y follows, any other
    ///     <c>%</c> text is copied as stored, and the city-type word is never capitalized (the RE's "%ct capitalized" near
    ///     miss).
    /// </summary>
    [Fact]
    public void ExpandEquipmentTemplate_ReadsOnlyTheThreeTokens()
    {
        var names = ArenaSyntheticNames.Generator();
        var full = names.Generate(0, false, ArenaBuildingNames.FullNameSeed(7, 31));

        Assert.Equal("%name 100% %z", Expand(names, "%name 100% %z"));
        Assert.Equal("At " + full, Expand(names, "At %n"));
        Assert.Equal(full + "'s", Expand(names, "%n's"));
        Assert.Equal("The metro metro", Expand(names, "The %ct %ct"));
        Assert.DoesNotContain("Metro", Expand(names, "The %ct"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     The RE's wilderness cells (tables/wild_names_64x64.json): seed <c>(gy &lt;&lt; 16) | gx</c>, tavern r % 23 twice,
    ///     temple r % 3 then r % 5. On the retail file (31, 29) is "Queen's Dagger" / "Brotherhood of Mercy", (0, 0)
    ///     "Green Griffin" / "Order of the Red Rose" (every draw 0).
    /// </summary>
    [Theory]
    [InlineData(0, 0, 0, 0, 0, 0)]
    [InlineData(63, 63, 19, 8, 0, 0)]
    [InlineData(31, 29, 15, 11, 1, 0)]
    [InlineData(32, 29, 9, 0, 2, 0)]
    [InlineData(33, 29, 3, 13, 0, 1)]
    [InlineData(30, 30, 20, 0, 0, 0)]
    [InlineData(17, 40, 19, 10, 2, 2)]
    [InlineData(34, 31, 18, 18, 1, 0)]
    [InlineData(29, 34, 22, 15, 2, 0)]
    public void WildernessNames_ReproduceTheReCells(int cellX, int cellY, int tavernFirst, int tavernSecond, int templeFirst,
        int templeSecond)
    {
        var pools = ArenaSyntheticNames.Pools;

        Assert.Equal((tavernFirst, tavernSecond), ArenaBuildingNames.WildernessTavernDraws(cellX, cellY));
        Assert.Equal((templeFirst, templeSecond), ArenaBuildingNames.WildernessTempleDraws(cellX, cellY));
        Assert.Equal($"T{tavernFirst} I{tavernSecond}", ArenaBuildingNames.WildernessTavernName(cellX, cellY, pools));
        Assert.Equal($"P{templeFirst} Q{templeFirst}.{templeSecond}",
            ArenaBuildingNames.WildernessTempleName(cellX, cellY, pools));
    }

    /// <summary>
    ///     The RE's wilderness near misses: the seed with its words swapped draws (31, 29) as cell (29, 31) does
    ///     ("Red Skull" / "Conclave of Mercy" on the retail file); the city's 5/9/10 temple ranges draw (32, 29)'s suffix
    ///     as 5 ("Conclave of the One") where the wilderness draws r % 5 = 0; and the suffix is never the coastal one.
    /// </summary>
    [Fact]
    public void WildernessNames_DifferFromEachNearMiss()
    {
        var pools = ArenaSyntheticNames.Pools;

        Assert.Equal((2, 12), ArenaBuildingNames.WildernessTavernDraws(29, 31));
        Assert.Equal((2, 0), ArenaBuildingNames.WildernessTempleDraws(29, 31));
        Assert.NotEqual(ArenaBuildingNames.WildernessTavernDraws(29, 31), ArenaBuildingNames.WildernessTavernDraws(31, 29));
        Assert.NotEqual(ArenaBuildingNames.WildernessTempleDraws(29, 31), ArenaBuildingNames.WildernessTempleDraws(31, 29));

        var random = new ArenaRandom(ArenaBuildingNames.WildernessSeed(32, 29));
        int first = random.NextInRange(0, ArenaBuildingNames.WildernessTemplePrefixDraw);
        int cityRangeSecond = random.NextInRange(0, ArenaGenerationTables.TempleSuffixCounts[first]);
        Assert.Equal((2, 5), (first, cityRangeSecond));
        Assert.Equal((2, 0), ArenaBuildingNames.WildernessTempleDraws(32, 29));

        Assert.Equal("T15 I11", ArenaBuildingNames.WildernessTavernName(31, 29, pools));
        Assert.NotEqual("T15 C11", ArenaBuildingNames.WildernessTavernName(31, 29, pools));
    }

    /// <summary>
    ///     The RE's window vectors: in window (31, 31) a door names the cell of its own chunk, one more on each axis past
    ///     voxel 63; window (40, 12) door (63, 64) names cell (40, 13).
    /// </summary>
    [Theory]
    [InlineData(31, 31, 10, 10, 31, 31)]
    [InlineData(31, 31, 70, 10, 32, 31)]
    [InlineData(31, 31, 10, 70, 31, 32)]
    [InlineData(31, 31, 100, 100, 32, 32)]
    [InlineData(40, 12, 63, 64, 40, 13)]
    [InlineData(40, 12, 64, 63, 41, 12)]
    public void WildernessCell_IsTheCellOfTheDoorsChunk(int windowX, int windowY, int column, int row, int cellX, int cellY)
    {
        Assert.Equal((cellX, cellY), ArenaBuildingNames.WildernessCell(windowX, windowY, column, row));
    }

    /// <summary>
    ///     A synthetic window (31, 31) holding the RE's four door vectors as taverns and temples (MENU[3] and MENU[4]) plus
    ///     doors the game never names: a house (MENU[2]), a tavern texture with bit 15 set and a word whose bytes differ.
    ///     Only the four are named, each by its chunk's cell: on the retail file "Restless Sword", "Crimson Golem",
    ///     "Brotherhood of Mercy" and "Conclave of Mercy".
    /// </summary>
    [Fact]
    public void Find_NamesOnlyTheTaverns_AndTemplesOfAWindow()
    {
        var map1 = new ushort[ArenaMemoryPlanes.CellCount];
        byte[] menu = [0x06, 0x07, 0x0A, 0x0B, 0x0C, 0x0E, 0x2E, 0x2F, 0x33, 0x34, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];
        map1[10 * 128 + 10] = 0x0B0B;
        map1[10 * 128 + 70] = 0x0B0B;
        map1[70 * 128 + 10] = 0x0C0C;
        map1[100 * 128 + 100] = 0x0C0C;
        map1[20 * 128 + 20] = 0x0A0A;
        map1[30 * 128 + 30] = 0x8B0B;
        map1[40 * 128 + 40] = 0x0B0C;

        var doors = ArenaWildernessBuildingDoors.Find(map1, menu, 31, 31, ArenaSyntheticNames.Pools);

        Assert.Equal(4, doors.Count);
        AssertDoor(doors[0], 10, 10, ArenaWildernessBuildingKind.Tavern, 31, 31, "T13 I13");
        AssertDoor(doors[1], 70, 10, ArenaWildernessBuildingKind.Tavern, 32, 31, "T7 I2");
        AssertDoor(doors[2], 10, 70, ArenaWildernessBuildingKind.Temple, 31, 32, "P1 Q1.0");
        AssertDoor(doors[3], 100, 100, ArenaWildernessBuildingKind.Temple, 32, 32, "P2 Q2.0");
        Assert.Equal(0x001F0020u, doors[1].Seed);
    }

    [Fact]
    public void Find_RefusesAPlaneThatIsNotAWindow()
    {
        byte[] menu = [0, 0, 0, 0x0B, 0x0C];

        Assert.Throws<ArgumentException>(() =>
            ArenaWildernessBuildingDoors.Find(new ushort[64 * 64], menu, 31, 31, ArenaSyntheticNames.Pools));
    }

    private static string Store(int race, int column, int row, int first, int second, int cityType)
    {
        return ArenaBuildingNames.EquipmentName(new ArenaBuildingRecord(column, row, first, second), ArenaSyntheticNames.Pools,
            ArenaSyntheticNames.Generator(), race, CityTypeWords[cityType]);
    }

    private static string Expand(ArenaNameGenerator names, string template)
    {
        return ArenaBuildingNames.ExpandEquipmentTemplate(template, 7, 31, names, 0, CityTypeWords[0]);
    }

    private static void AssertDoor(ArenaWildernessBuildingDoor door, int column, int row, ArenaWildernessBuildingKind kind,
        int cellX, int cellY, string name)
    {
        Assert.Equal((column, row, kind, cellX, cellY, name),
            (door.Column, door.Row, door.Kind, door.CellX, door.CellY, door.Name));
    }
}
