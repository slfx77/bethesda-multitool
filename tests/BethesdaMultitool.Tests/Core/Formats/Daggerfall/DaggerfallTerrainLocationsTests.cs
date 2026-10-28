using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     FALL.EXE's location pass (<see cref="DaggerfallTerrainLocations" />: sub_8649F's search, sub_88281's flatten, the
///     marks sub_88732 keeps) and the city stamp sub_88551, on the synthetic region table of
///     <see cref="DaggerfallTerrainFixture" /> and hand-built maps.
/// </summary>
public sealed class DaggerfallTerrainLocationsTests
{
    /// <summary>
    ///     ⚑ sub_88281's rectangles: the 6 x 6 city (variant 1, X &amp; 0x7FFF = 4,096, Z &amp; 0x7FFF = 4,097) starts at
    ///     column ((4,096 + 0x600) &amp; 0x7FFF) &gt;&gt; 8 = 22 and row 128 - (((6 &lt;&lt; 12) + 4,097 - 0x601) &amp; 0x7FFF)
    ///     &gt;&gt; 8 = 22, 16 x (6 - 1) + 8 = 88 a side; the 1 x 1 site (variant 2, nibbles 3) at column 54, row 54, 24 a
    ///     side. FALL.EXE flattens them to levels 20 and 43 on S-A (receipt d08). ⚠ Near misses: no + 1 gives 19 and 42; the
    ///     city's footprint rectangle would be column 16, row 16, 96 x 96.
    /// </summary>
    [Fact]
    public void FlattenRectangles()
    {
        var table = DaggerfallTerrainFixture.RegionTable();

        Assert.Equal((1, 22, 22, 88, 88), DaggerfallTerrainLocations.Rectangle(table[0]));
        Assert.Equal((2, 54, 54, 24, 24), DaggerfallTerrainLocations.Rectangle(table[1]));
        Assert.Equal((3_280_896, 9_801_729, 6, 6, (byte)0x00), (table[0].MapTableX, table[0].MapTableZ,
            table[0].MapTableWidthNibble, table[0].MapTableHeightNibble, (byte)(table[0].MapTableTypeByte & 0x3E)));

        var arrival = Arrive(DaggerfallTerrainFixture.ScenarioA);
        var city = arrival.Passes[0].Plateau!;
        Assert.Equal((20, 280), (city.Level, city.LevelUnits));
        Assert.Equal((22, 22), (city.MapColumn, city.MapRow));
        Assert.True(city.HoldsQuad(22, 22));
        Assert.True(city.HoldsQuad(22 + 86, 22 + 86));
        Assert.False(city.HoldsQuad(22 + 87, 22));
        var site = arrival.Passes[2].Plateau!;
        Assert.Equal((43, 54, 182), (site.Level, site.MapColumn, site.MapRow));
        Assert.Equal(43, arrival.Maps.HeightIndex(182, 54));
        Assert.Equal(43, arrival.Maps.HeightIndex(182 + 23, 54 + 23));
    }

    /// <summary>
    ///     ⚑ The level is floor(border mean) + 1 (review WR-09): an 8 x 8 rectangle whose 28 border cells hold 27 tens and one
    ///     30 (mean 300 / 28 = 10.71) and whose interior holds 40 becomes 11 everywhere, its scenery 0. ⚠ Near misses: the
    ///     rounded mean + 1 gives 12, the interior mean + 1 gives 41 (S-A's plateaus, means 19.29 and 42.34, cannot separate
    ///     the rounded mean).
    /// </summary>
    [Fact]
    public void FlattenTakesTheFloorOfTheBorderMean()
    {
        var site = DaggerfallTerrainFixture.Region(DaggerfallMapsFixture.Make("Hand Site", 100 * 128 + 64,
            (499 - 200) * 128 + 64, 3, 400,
            tableEntry: DaggerfallTerrainFixture.Entry(200100, 100 * 32768 + 10240, 3, 298 * 32768 + 10241, 2, 2)))[0];
        Assert.Equal((2, 54, 70, 8, 8), DaggerfallTerrainLocations.Rectangle(site));
        var maps = DaggerfallTerrainMaps.Fresh();
        for (var row = 70; row < 78; row++)
        {
            for (var column = 54; column < 62; column++)
            {
                var border = row is 70 or 77 || column is 54 or 61;
                maps.Memory[DaggerfallTerrainMaps.Heights + (row << 8) + column] = (byte)(border ? 10 : 40);
                maps.Memory[DaggerfallTerrainMaps.Scenery + (row << 8) + column] = 0x0C;
            }
        }

        maps.Memory[DaggerfallTerrainMaps.Heights + (70 << 8) + 54] = 30;

        var plateau = DaggerfallTerrainLocations.Flatten(maps, 0, site);

        Assert.True(plateau.IsFlattened);
        Assert.Equal(11, plateau.Level);
        Assert.Equal(11, maps.HeightIndex(73, 57));
        Assert.Equal(11, maps.HeightIndex(70, 54));
        Assert.Equal(0, maps.SceneryByte(77, 61));
        Assert.Equal(DaggerfallTerrainMaps.FreshHeight, maps.RawHeight(78, 54));
        Assert.NotEqual(12, plateau.Level);
        Assert.NotEqual(41, plateau.Level);
    }

    /// <summary>
    ///     sub_8649F is a binary search over the MAPTABLE's keys (dword +0 &amp; 0xFFFFF): both synthetic entries are found
    ///     in the sorted table; with the two entries out of order the site's search ends one past the table (lo = count) and
    ///     misses it. ⚠ Near miss: a linear search finds both in the unsorted table.
    /// </summary>
    [Fact]
    public void BinarySearchFindsSortedEntries()
    {
        var table = DaggerfallTerrainFixture.RegionTable();

        Assert.Same(table[0], DaggerfallTerrainLocations.Find(table, 200100, out var cityPast));
        Assert.Same(table[1], DaggerfallTerrainLocations.Find(table, 201100, out var sitePast));
        Assert.False(cityPast || sitePast);

        var unsorted = new[] { table[1], table[0] };
        Assert.Same(table[0], DaggerfallTerrainLocations.Find(unsorted, 200100, out _));
        Assert.Null(DaggerfallTerrainLocations.Find(unsorted, 201100, out var unsortedPast));
        Assert.True(unsortedPast);
    }

    /// <summary>
    ///     ⚑ A block mate's pixel above the table's last key ends the search one past the table (review WR-02: 148 retail
    ///     searches on 71 arrivals, none of a location's own pixel): BMT takes that heap dword to hold no match and says so
    ///     (approximation A12); a pixel between keys ends inside the table with no such read.
    /// </summary>
    [Fact]
    public void SearchPastTheTableIsNoMatch()
    {
        var table = DaggerfallTerrainFixture.RegionTable();

        Assert.Null(DaggerfallTerrainLocations.Find(table, 201101, out var past));
        Assert.True(past);
        Assert.Null(DaggerfallTerrainLocations.Find(table, 200101, out var inside));
        Assert.False(inside);
        Assert.Null(DaggerfallTerrainLocations.Find([], 200100, out var empty));
        Assert.True(empty);

        var arrival = Arrive(DaggerfallTerrainFixture.ScenarioA);
        Assert.Equal([false, false, false, true], arrival.Passes.Select(static pass => pass.SearchReadPastEnd));
        Assert.True(arrival.AnySearchReadPastEnd);
    }

    /// <summary>
    ///     The pass visits a slot only when its mark differs from its resident pixel: a second pass over S-A's arrival
    ///     state draws nothing; the slots without a location (1 and 3) still got their scenery pass (2,934 and 6,303
    ///     sprites). ⚠ Near miss: a pass ignoring the marks redraws every slot.
    /// </summary>
    [Fact]
    public void PassVisitsOnlyChangedSlots()
    {
        var arrival = Arrive(DaggerfallTerrainFixture.ScenarioA);
        var before = (byte[])arrival.Maps.Memory.Clone();
        var random = new DaggerfallTerrainRandom(arrival.FinalState);

        var again = DaggerfallTerrainLocations.LocationPass(arrival.Maps, DaggerfallTerrainFixture.RegionTable(),
            DaggerfallTerrainFixture.NatureTable(), new DaggerfallTerrainThresholds(3, 15, 75, 110), random);

        Assert.Empty(again);
        Assert.Equal(0, random.Calls);
        Assert.Equal(before, arrival.Maps.Memory);
        Assert.Equal(arrival.Maps.Resident, arrival.Maps.Marks);
        Assert.Equal((2934, 6303), (arrival.Passes[1].Sprites, arrival.Passes[3].Sprites));
        Assert.Null(arrival.Passes[1].Plateau);
    }

    /// <summary>
    ///     ⚑ sub_88551 writes a block's 16 x 16 ground into the player's slot (RE-31): (Z0 &amp; 0x7FFF) = 4,097 puts row 0
    ///     of the block on map row 128 - 16 = 112, X0 &amp; 0x7FFF = 4,096 on column 16, 256 cells; a 0xFF tile and a record
    ///     of 0x38 or more are not written, a 0xFF scenery byte keeps the map's bits 0 and 1, a scenery value of 33 (0x84) is
    ///     not written, 32 (0x80) is. When (Z0 &amp; 0x7FFF) is 1 the block goes one row south: rows 1 to 15, 240 cells, map
    ///     row 0 left alone. No resident slot holds the player's pixel: nothing is written. ⚠ Near miss: ignoring the shift
    ///     puts that block on rows 128 to 143, the next slot.
    /// </summary>
    [Fact]
    public void StampWritesRmbGroundAsSub88551()
    {
        const int pixel = 200100;
        var tiles = Enumerable.Repeat(new DaggerfallRmbGroundTile(5), 256).ToArray();
        tiles[0] = new DaggerfallRmbGroundTile(0xFF);
        tiles[1] = new DaggerfallRmbGroundTile(0x38);
        var scenery = Enumerable.Repeat(new DaggerfallRmbGroundScenery(0x08), 256).ToArray();
        scenery[2] = new DaggerfallRmbGroundScenery(0xFF);
        scenery[3] = new DaggerfallRmbGroundScenery(0x84);
        scenery[4] = new DaggerfallRmbGroundScenery(0x80);
        var maps = DaggerfallTerrainMaps.Fresh();
        maps.Resident[0] = pixel;
        maps.Memory[DaggerfallTerrainMaps.Tiles + (112 << 8) + 16] = 7;
        maps.Memory[DaggerfallTerrainMaps.Tiles + (112 << 8) + 17] = 9;
        maps.Memory[DaggerfallTerrainMaps.Scenery + (112 << 8) + 18] = 0x0F;
        maps.Memory[DaggerfallTerrainMaps.Scenery + (112 << 8) + 19] = 0x10;

        var count = DaggerfallTerrainLocations.StampBlock(maps, pixel, 100 * 32768 + 0x1000, 299 * 32768 + 4097, tiles,
            scenery);

        Assert.Equal(new DaggerfallTerrainStampCount(0, false, 254, 254, 1), count);
        Assert.Equal((7, 9, 5), (maps.Tile(112, 16), maps.Tile(112, 17), maps.Tile(127, 31)));
        Assert.Equal((0x03, 0x10, 0x80, 0x08), (maps.SceneryByte(112, 18), maps.SceneryByte(112, 19),
            maps.SceneryByte(112, 20), maps.SceneryByte(127, 31)));
        Assert.Equal(0, maps.Tile(111, 16));

        var shifted = DaggerfallTerrainMaps.Fresh();
        shifted.Resident[0] = pixel;
        var plain = Enumerable.Repeat(new DaggerfallRmbGroundTile(5), 256).ToArray();
        var marks = Enumerable.Repeat(new DaggerfallRmbGroundScenery(0x08), 256).ToArray();
        var moved = DaggerfallTerrainLocations.StampBlock(shifted, pixel, 100 * 32768 + 0x1000, 299 * 32768 + 1, plain,
            marks);
        Assert.Equal(new DaggerfallTerrainStampCount(0, true, 240, 240, 0), moved);
        Assert.Equal((0, 5, 5, 0), (shifted.Tile(0, 16), shifted.Tile(1, 16), shifted.Tile(15, 31), shifted.Tile(16, 16)));
        Assert.Equal(0, shifted.Tile(128, 16));

        var elsewhere = DaggerfallTerrainMaps.Fresh();
        Assert.Equal(new DaggerfallTerrainStampCount(-1, false, 0, 0, 0),
            DaggerfallTerrainLocations.StampBlock(elsewhere, pixel, 0, 1, plain, marks));
    }

    private static DaggerfallTerrainArrivalResult Arrive(DaggerfallTerrainFixture.Scenario scenario)
    {
        return DaggerfallTerrainArrival.Run(new DaggerfallTerrainArrivalInputs(DaggerfallTerrainFixture.WoodsFile(),
            scenario.Column, scenario.Row, DaggerfallTerrainFixture.RegionTable(), DaggerfallTerrainFixture.NatureTable(),
            []), TestContext.Current.CancellationToken);
    }
}
