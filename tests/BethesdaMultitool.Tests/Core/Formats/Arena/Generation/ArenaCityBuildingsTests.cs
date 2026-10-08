using BethesdaMultitool.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>
///     The building pass (1194:3EC3 with 1194:40CF) and the name composers (1194:E539, E5BE, E626)
///     over the synthetic executable and a synthetic MAP1 plane.
/// </summary>
public sealed class ArenaCityBuildingsTests
{
    [Fact]
    public void ReadHeaderCounts_ReadsTheThreeMhdrWords()
    {
        var mif = new byte[6 + 61];
        "MHDR"u8.CopyTo(mif);
        mif[4] = 61;
        mif[6 + 0x1B] = 2;
        mif[6 + 0x1D] = 3;
        mif[6 + 0x1F] = 1;

        Assert.Equal(new ArenaBuildingCounts(2, 3, 1), ArenaCityBuildings.ReadHeaderCounts(mif));
    }

    [Fact]
    public void Build_ScansDoorsInPlaneOrderAndCapsCountsByTheHeaders()
    {
        var tables = ArenaGenerationTables.Read(ArenaSyntheticExecutable.CreateLoadImage());
        var template = ArenaCityTemplate.Select(tables, 0, 9);
        var map1 = new ushort[ArenaMemoryPlanes.CellCount];
        byte[] menu = [0x20, 0x21, 0x22, 0x23, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x24, 0xFF, 0xFF, 0xFF, 0xFF];
        map1[5 * 128 + 7] = 0x2121;
        map1[2 * 128 + 9] = 0x2121;
        map1[9 * 128 + 1] = 0x2121;
        map1[3 * 128 + 3] = 0x2020;
        map1[4 * 128 + 4] = 0x2323;
        map1[6 * 128 + 6] = 0x2222;
        map1[1 * 128 + 2] = 0x2424;

        // Every placed block declares one of each, so the header sums are the placed-block count.
        var buildings = ArenaCityBuildings.Build(template, 0x00640032, tables, map1, menu, _ => new ArenaBuildingCounts(1, 1, 1), []);

        (int, int)[] doors = [(9, 2), (7, 5), (1, 9)];
        Assert.Equal(doors, buildings.Taverns.Select(r => (r.Column, r.Row)));
        Assert.Single(buildings.EquipmentStores);
        Assert.Single(buildings.Temples);
        Assert.Equal(new ArenaBuildingCounts(3, 1, 1), buildings.Counts);
        Assert.Equal((6 << 8) | 6, buildings.MagesGuildCell);
        Assert.Equal((1 << 8) | 2, buildings.PalaceCell);
        Assert.All(buildings.Taverns, r => Assert.InRange(r.First, 0, 22));
        Assert.Equal(3, buildings.Taverns.Select(r => (r.First, r.Second)).Distinct().Count());
    }

    [Fact]
    public void Build_StoresAndTemplesRestartFromTheCitySeed()
    {
        var tables = ArenaGenerationTables.Read(ArenaSyntheticExecutable.CreateLoadImage());
        var template = ArenaCityTemplate.Select(tables, 0, 9);
        var map1 = new ushort[ArenaMemoryPlanes.CellCount];
        byte[] menu = [0x20, 0x21, 0xFF, 0x23, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];
        map1[100] = 0x2020;
        map1[200] = 0x2323;

        var buildings = ArenaCityBuildings.Build(template, 0x00640032, tables, map1, menu, _ => new ArenaBuildingCounts(0, 9, 9), []);

        // The store's first draw is the seed's first draw, r % 20; the temple's is r % 3.
        var first = new ArenaRandom(0x00640032).Next();
        Assert.Equal(first % 20, buildings.EquipmentStores[0].First);
        Assert.Equal(first % 3, buildings.Temples[0].First);
        Assert.Null(buildings.MagesGuildCell);
        Assert.Equal(0, buildings.Counts.Taverns);
    }

    [Fact]
    public void Names_ComposeFromThePools()
    {
        var pools = new ArenaBuildingNamePools(
            ["Red", "Blue"], ["Ship", "Gull"], ["Wolf", "Bird"], ["Order of ", "Hall of "],
            [["Stars", "Moons"], ["Rain"], ["Ash"]], ["%n's", "Used"], ["Store", "Wares"]);

        Assert.Equal("Blue Gull", ArenaCityBuildings.TavernName(new ArenaBuildingRecord(0, 0, 1, 1), pools, true));
        Assert.Equal("Blue Bird", ArenaCityBuildings.TavernName(new ArenaBuildingRecord(0, 0, 1, 1), pools, false));
        Assert.Equal("Order of Moons", ArenaCityBuildings.TempleName(new ArenaBuildingRecord(0, 0, 0, 1), pools));
        Assert.Equal("Hall of Rain", ArenaCityBuildings.TempleName(new ArenaBuildingRecord(0, 0, 1, 0), pools));
        Assert.Equal("%n's Wares", ArenaCityBuildings.EquipmentTemplate(new ArenaBuildingRecord(0, 0, 0, 1), pools));
    }
}
