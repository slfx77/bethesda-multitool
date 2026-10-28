using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     FALL.EXE's terrain build (<see cref="DaggerfallTerrainBuilder" />) and arrival (<see cref="DaggerfallTerrainArrival" />)
///     on the synthetic fixture <see cref="DaggerfallTerrainFixture" />: every digest, draw count, final generator state,
///     sprite count and water count below is what FALL.EXE 1.07's own code produced on these bytes under the verifier's rig
///     (receipt <c>design/out/d08_synthetic_oracle.json</c>), and the hand cases restate the engine's arithmetic.
/// </summary>
/// <remarks>
///     Near misses on S-A after the pass (heights / scenery / tiles bytes differing, the verifier's model with one rule
///     changed, receipt d08): the center as a mean of four 7,899 / 31,678 / 30,858; edges once 40,529 / 31,741 / 55,872; no
///     noise 55,093 / 30,901 / 53,032; symmetric noise 55,412 / 32,199 / 53,511; the C runtime generator 40,864 / 31,692 /
///     55,646; seed = pixel index 40,774 / 31,923 / 55,673; copying 129 rows 401 / 31,340 / 23,798; the grid transposed
///     28,211 / 32,035 / 27,598; rows flipped 7,199 / 943 / 11,633; no dither 5,980 / 33,084 / 55,237; no water flatten
///     9,042 / 3,664 / 14,682; flatten to 0 9,034 / 402 / 5,697; no stray write 4 / 403 / 5,729; no despeckle 4 / 1,236 /
///     11,790; no slope 62 / 30,854 / 30,809; autotile b and r swapped 5 / 3,151 / 28,082; autotile reversed 6 / 2,322 /
///     44,563; scenery reseeded 55 / 30,017 / 0; scenery band-0 row 0 / 12,502 / 0. Each digest below therefore fails on
///     every one of them.
/// </remarks>
public sealed class DaggerfallTerrainBuilderTests
{
    private static readonly DaggerfallTerrainThresholds RetailSet0 = new(3, 15, 75, 110);

    public static TheoryData<string> Scenarios => new() { DaggerfallTerrainFixture.ScenarioA.Name, DaggerfallTerrainFixture.ScenarioB.Name };

    /// <summary>
    ///     ⚑ Both synthetic arrivals equal FALL.EXE: the four maps after the full reload and after the location pass, the
    ///     load and pass draws, the final generator state, the sprites per slot, the water-level cells per slot and the
    ///     two plateaus (slot 0 column 22, row 22, 88 x 88, level 20; slot 2 column 54, row 54, 24 x 24, level 43). Slot 3's
    ///     pixel (201101) lies above the table's last key (201100), so its search ends one past the table (approximation
    ///     A12) and finds nothing, as FALL.EXE's does on these bytes. The arrival entry point
    ///     (<see cref="DaggerfallTerrainArrival.Run" />) gives the same maps as the steps run here.
    /// </summary>
    /// <param name="name">The scenario.</param>
    [Theory]
    [MemberData(nameof(Scenarios))]
    public void SyntheticArrivals_MatchFallExe(string name)
    {
        var token = TestContext.Current.CancellationToken;
        var (scenario, expected) = name == DaggerfallTerrainFixture.ScenarioA.Name
            ? (DaggerfallTerrainFixture.ScenarioA, ExpectedA)
            : (DaggerfallTerrainFixture.ScenarioB, ExpectedB);
        var woods = DaggerfallTerrainFixture.WoodsFile();
        var maps = DaggerfallTerrainMaps.Fresh();
        var random = new DaggerfallTerrainRandom(1);

        var order = DaggerfallTerrainBuilder.FullReload(maps, woods, scenario.Column, scenario.Row, random, token);

        Assert.Equal(expected.Load, Digests(maps));
        Assert.Equal(expected.LoadDraws, random.Calls);
        Assert.Equal(expected.WaterCells, WaterCells(maps));
        var loadDraws = random.Calls;
        Array.Clear(maps.Marks);
        var window = woods.ThresholdSet(order.Last.ThresholdSetIndex);
        var passes = DaggerfallTerrainLocations.LocationPass(maps, DaggerfallTerrainFixture.RegionTable(),
            DaggerfallTerrainFixture.NatureTable(), window, random);

        Assert.Equal(expected.Pass, Digests(maps));
        Assert.Equal(expected.PassDraws, random.Calls - loadDraws);
        Assert.Equal(expected.FinalState, random.State);
        Assert.Equal([0, 1, 2, 3], passes.Select(static pass => pass.Slot));
        Assert.Equal(expected.Sprites, passes.Select(static pass => pass.Sprites));
        Assert.Equal(expected.Sprites, SpriteCells(maps));
        Assert.Equal([false, false, false, true], passes.Select(static pass => pass.SearchReadPastEnd));
        var city = Assert.IsType<DaggerfallTerrainPlateau>(passes[0].Plateau);
        Assert.Equal((1, 22, 22, 88, 88, 20), (city.Variant, city.Column, city.Row, city.Width, city.Height, city.Level));
        var site = Assert.IsType<DaggerfallTerrainPlateau>(passes[2].Plateau);
        Assert.Equal((2, 54, 54, 24, 24, 43), (site.Variant, site.Column, site.Row, site.Width, site.Height, site.Level));
        Assert.Null(passes[1].Plateau);
        Assert.Null(passes[3].Plateau);

        var arrival = DaggerfallTerrainArrival.Run(new DaggerfallTerrainArrivalInputs(woods, scenario.Column, scenario.Row,
            DaggerfallTerrainFixture.RegionTable(), DaggerfallTerrainFixture.NatureTable(), []), token);
        Assert.Equal(maps.Memory, arrival.Maps.Memory);
        Assert.Equal((expected.LoadDraws, expected.PassDraws, expected.FinalState),
            (arrival.LoadDraws, arrival.PassDraws, arrival.FinalState));
        Assert.Empty(arrival.StampCounts);
    }

    /// <summary>
    ///     ⚑ The full reload builds the arrival pixel first, then its column partner, its row partner and the diagonal
    ///     (V-4): arrival (101, 201) builds slots 3, 2, 1, 0 and (100, 200) slots 0, 1, 2, 3; the last record read is the
    ///     scenery pass's window (surface-14), D's set 0 for S-A and A's set 2 for S-B. ⚠ Near miss: a fixed north-west-first
    ///     order builds S-B as S-A (its digests differ from S-B's on every map but the wet one).
    /// </summary>
    [Fact]
    public void FullReloadOrderFollowsTheArrivalSlot()
    {
        Assert.Equal([(0, 200100), (1, 200101), (2, 201100), (3, 201101)], DaggerfallTerrainBuilder.Order(100, 200));
        Assert.Equal([(3, 201101), (2, 201100), (1, 200101), (0, 200100)], DaggerfallTerrainBuilder.Order(101, 201));
        Assert.Equal([(1, 200101), (0, 200100), (3, 201101), (2, 201100)], DaggerfallTerrainBuilder.Order(101, 200));

        var woods = DaggerfallTerrainFixture.WoodsFile();
        var a = DaggerfallTerrainBuilder.FullReload(DaggerfallTerrainMaps.Fresh(), woods, 100, 200,
            new DaggerfallTerrainRandom(1), TestContext.Current.CancellationToken);
        var b = DaggerfallTerrainBuilder.FullReload(DaggerfallTerrainMaps.Fresh(), woods, 101, 201,
            new DaggerfallTerrainRandom(1), TestContext.Current.CancellationToken);
        Assert.Equal((201101, (byte)0), (a.Last.PixelIndex, a.Last.ThresholdSetIndex));
        Assert.Equal((200100, (byte)2), (b.Last.PixelIndex, b.Last.ThresholdSetIndex));
        Assert.Equal(new DaggerfallTerrainThresholds(3, 10, 20, 60), woods.ThresholdSet(b.Last.ThresholdSetIndex));
        Assert.NotEqual(ExpectedA.Pass.Scenery, ExpectedB.Pass.Scenery);
    }

    /// <summary>
    ///     The midpoint of a square is the mean of its two diagonal means: noise 0, corners 41 (north-west), 43 (north-east),
    ///     42 (south-west) and 42 (south-east) of the first square give vertex (16, 16) = ((41 + 42) &gt;&gt; 1 + (43 + 42)
    ///     &gt;&gt; 1) &gt;&gt; 1 = 41. ⚠ Near miss: the mean of four is 42.
    /// </summary>
    [Fact]
    public void CenterIsMeanOfDiagonalMeans()
    {
        var grid = Enumerable.Repeat((byte)50, 25).ToArray();
        (grid[0], grid[1], grid[5], grid[6]) = (41, 43, 42, 42);
        var maps = DaggerfallTerrainMaps.Fresh();

        DaggerfallTerrainBuilder.BuildPixel(maps, 0, Record(grid), RetailSet0, new DaggerfallTerrainRandom(1));

        Assert.Equal(41, maps.HeightIndex(16, 16));
        Assert.Equal(41, maps.HeightIndex(0, 0));
        Assert.Equal(43, maps.HeightIndex(0, 32));
    }

    /// <summary>
    ///     The copy-out keeps work rows 0 to 127: noise 0 with column 0's control points 40, 40, 40, 40, 80 gives column 0
    ///     rows 112, 120, 124, 126 and 127 = 60, 70, 75, 77, 78 (hand: the midpoints toward 80), and the map's row 128, the
    ///     south pixel's row 0, keeps the fresh 0xFF. ⚠ Near miss: copying 129 rows writes 80 into the south pixel's row 0.
    /// </summary>
    [Fact]
    public void CopyOutDropsWorkRow128()
    {
        var grid = Enumerable.Repeat((byte)40, 25).ToArray();
        grid[20] = 80;
        var maps = DaggerfallTerrainMaps.Fresh();

        DaggerfallTerrainBuilder.BuildPixel(maps, 0, Record(grid), RetailSet0, new DaggerfallTerrainRandom(1));

        Assert.Equal([60, 70, 75, 77, 78], new[] { 112, 120, 124, 126, 127 }.Select(row => maps.HeightIndex(row, 0)));
        Assert.Equal(DaggerfallTerrainMaps.FreshHeight, maps.RawHeight(128, 0));
    }

    /// <summary>
    ///     ⚑ The water tile is dithered (V-2): band-1 vertices step down into it, so S-A's slot 1 (the coast) holds 8,873
    ///     vertices at the water level 3 and slot 0 161; S-B's slot 3 holds 150 because B's water flatten, built after D,
    ///     wrote into D (V-4). ⚠ Near miss: water as h &lt;= 3 alone (no dither) changes 5,980 heights of S-A.
    /// </summary>
    [Fact]
    public void WaterIsDitheredAboveTheThreshold()
    {
        Assert.Equal([161, 8873, 0, 0], ExpectedA.WaterCells);
        Assert.Equal([37, 8873, 2, 150], ExpectedB.WaterCells);
        var maps = DaggerfallTerrainMaps.Fresh();
        DaggerfallTerrainBuilder.FullReload(maps, DaggerfallTerrainFixture.WoodsFile(), 100, 200,
            new DaggerfallTerrainRandom(1), TestContext.Current.CancellationToken);
        Assert.Equal(ExpectedA.WaterCells, WaterCells(maps));
    }

    /// <summary>
    ///     A class-0 vertex sets its 3 x 3 neighborhood to the water level after a stray write at the quadrant's origin plus
    ///     4 x the record's set (0x153D27): set 5 writes row 0, column 20. Its tile then despeckles: water amid four grass
    ///     (tile 2) neighbors becomes Despeckle[(2 &lt;&lt; 2) + 0] = 23; grass amid water becomes Despeckle[2] = 19.
    ///     ⚠ Near misses: no stray write leaves (0, 20) at 40; no despeckle leaves the tiles 0 and 2.
    /// </summary>
    [Fact]
    public void StrayWriteAndDespeckle()
    {
        var maps = DaggerfallTerrainMaps.Fresh();
        Fill(maps, DaggerfallTerrainMaps.Heights, 40);
        Fill(maps, DaggerfallTerrainMaps.Tiles, 2);
        maps.Memory[DaggerfallTerrainMaps.Tiles + (40 << 8) + 40] = 0;

        var unknown = DaggerfallTerrainBuilder.WaterAndDespeckle(maps, 0, 5, 3);

        Assert.Equal(0, unknown);
        Assert.Equal(3, maps.HeightIndex(0, 20));
        Assert.Equal(40, maps.HeightIndex(0, 21));
        for (var row = 39; row <= 41; row++)
        {
            for (var column = 39; column <= 41; column++)
            {
                Assert.Equal(3, maps.HeightIndex(row, column));
            }
        }

        Assert.Equal(40, maps.HeightIndex(42, 40));
        Assert.Equal(23, maps.Tile(40, 40));

        var water = DaggerfallTerrainMaps.Fresh();
        Fill(water, DaggerfallTerrainMaps.Heights, 40);
        water.Memory[DaggerfallTerrainMaps.Tiles + (60 << 8) + 60] = 2;
        DaggerfallTerrainBuilder.WaterAndDespeckle(water, 0, 0, 3);
        Assert.Equal(19, water.Tile(60, 60));
        Assert.Equal(0, water.Tile(60, 61));
    }

    /// <summary>
    ///     The slope pass reads raw bytes as signed differences: 0x05 beside 0x85 differs by exactly 0x80, which reads -128,
    ///     so nothing is drawn (the generator's calls stay 0); a step of 4 draws for both vertices beside it, and x &lt; 16 is
    ///     always true, so a grass tile becomes rock (3) and a water tile (0) is kept. ⚠ Near miss: "0x80 is steep" draws and
    ///     makes rock.
    /// </summary>
    [Fact]
    public void SlopeOf0x80IsNotSteep()
    {
        var maps = DaggerfallTerrainMaps.Fresh();
        Fill(maps, DaggerfallTerrainMaps.Heights, 0x05);
        maps.Memory[DaggerfallTerrainMaps.Heights + 1] = 0x85;
        maps.Memory[DaggerfallTerrainMaps.Tiles] = 2;
        var random = new DaggerfallTerrainRandom(1);

        DaggerfallTerrainBuilder.Slope(maps, 0, random);

        Assert.Equal(0, random.Calls);
        Assert.Equal(2, maps.Tile(0, 0));

        maps.Memory[DaggerfallTerrainMaps.Heights + 1] = 0x09;
        DaggerfallTerrainBuilder.Slope(maps, 0, random);
        Assert.Equal(2, random.Calls);
        Assert.Equal(3, maps.Tile(0, 0));
        Assert.Equal(0, maps.Tile(0, 1));
    }

    /// <summary>
    ///     The autotiler picks by k = 64 d + 16 s + 4 b + r over the classes of a vertex (s), the one below (b), the one to the
    ///     right (r) and the diagonal (d): (s, b, r, d) = (2, 0, 2, 2) is k 162, tile 214 (record 22, turn 3), flip 0; (0, 1,
    ///     2, 0) is k 6 = 0xFE, so the diagonal takes the right tile and k 134 gives tile 85. ⚠ Near misses: b and r swapped
    ///     (k 168) gives 86; no retry leaves the second vertex's tile 0.
    /// </summary>
    [Fact]
    public void AutotilePicksByClassIndex()
    {
        var maps = DaggerfallTerrainMaps.Fresh();
        var tiles = DaggerfallTerrainMaps.Tiles;
        (maps.Memory[tiles], maps.Memory[tiles + 0x100], maps.Memory[tiles + 1], maps.Memory[tiles + 0x101]) = (2, 0, 2, 2);
        var v = (10 << 8) | 10;
        (maps.Memory[tiles + v], maps.Memory[tiles + v + 0x100], maps.Memory[tiles + v + 1], maps.Memory[tiles + v + 0x101]) =
            (0, 1, 2, 0);

        DaggerfallTerrainBuilder.Autotile(maps);

        Assert.Equal((214, 0), (maps.Tile(0, 0), maps.SceneryByte(0, 0) & 3));
        Assert.Equal(85, maps.Tile(10, 10));
        Assert.Equal((214, 0xFE, 85, 86), (DaggerfallTerrainTables.AutotileRecord[162],
            DaggerfallTerrainTables.AutotileRecord[6], DaggerfallTerrainTables.AutotileRecord[134],
            DaggerfallTerrainTables.AutotileRecord[168]));
    }

    /// <summary>
    ///     The planarity pass walks the flat memory: at row 255 a quad's south corners are the next map's (scenery) row 0, so
    ///     a level row 255 over scenery bytes 10 and 50 sets bit 7 at (255, 0) and scenery bytes 0 and 0 at (255, 2) do not.
    ///     ⚠ Near miss: a torus reads heights row 0 (level) and clears it.
    /// </summary>
    [Fact]
    public void PlanarityReadsTheNextMapAtRow255()
    {
        var maps = DaggerfallTerrainMaps.Fresh();
        Fill(maps, DaggerfallTerrainMaps.Heights, 0);
        maps.Memory[DaggerfallTerrainMaps.Scenery] = 10;
        maps.Memory[DaggerfallTerrainMaps.Scenery + 1] = 50;

        DaggerfallTerrainBuilder.MarkNonPlanar(maps);

        Assert.Equal(0x80, maps.RawHeight(255, 0));
        Assert.Equal(0x80, maps.RawHeight(255, 1));
        Assert.Equal(0, maps.RawHeight(255, 2));
        Assert.Equal(0, maps.RawHeight(254, 0));
    }

    /// <summary>
    ///     A record whose byte 9 selects FALL.EXE's 64 KiB explicit-height path (low five bits set; no retail record does) is
    ///     refused, never built another way.
    /// </summary>
    [Fact]
    public void ExplicitHeightRecordsAreRefused()
    {
        var record = Record(Enumerable.Repeat((byte)50, 25).ToArray()) with { NoiseByte = 0x3F };

        Assert.True(record.HasExplicitHeights);
        Assert.Throws<NotSupportedException>(() => DaggerfallTerrainBuilder.BuildPixel(DaggerfallTerrainMaps.Fresh(), 0,
            record, RetailSet0, new DaggerfallTerrainRandom(1)));
    }

    internal static (string Heights, string Scenery, string Tiles, string Wet) Digests(DaggerfallTerrainMaps maps)
    {
        return (DaggerfallTerrainFixture.Sha256(maps.Map(DaggerfallTerrainMaps.Heights)),
            DaggerfallTerrainFixture.Sha256(maps.Map(DaggerfallTerrainMaps.Scenery)),
            DaggerfallTerrainFixture.Sha256(maps.Map(DaggerfallTerrainMaps.Tiles)),
            DaggerfallTerrainFixture.Sha256(maps.Map(DaggerfallTerrainMaps.Wet)));
    }

    internal static int[] SpriteCells(DaggerfallTerrainMaps maps)
    {
        var counts = new int[DaggerfallTerrainMaps.Slots];
        for (var slot = 0; slot < counts.Length; slot++)
        {
            var origin = DaggerfallTerrainMaps.QuadrantOffset(slot);
            for (var row = 0; row < DaggerfallTerrainMaps.QuadrantSide; row++)
            {
                for (var column = 0; column < DaggerfallTerrainMaps.QuadrantSide; column++)
                {
                    if (maps.Memory[DaggerfallTerrainMaps.Scenery + origin + (row << 8) + column] >> 2 != 0)
                    {
                        counts[slot]++;
                    }
                }
            }
        }

        return counts;
    }

    private static int[] WaterCells(DaggerfallTerrainMaps maps)
    {
        var counts = new int[DaggerfallTerrainMaps.Slots];
        for (var slot = 0; slot < counts.Length; slot++)
        {
            var origin = DaggerfallTerrainMaps.QuadrantOffset(slot);
            for (var row = 0; row < DaggerfallTerrainMaps.QuadrantSide; row++)
            {
                for (var column = 0; column < DaggerfallTerrainMaps.QuadrantSide; column++)
                {
                    if ((maps.Memory[DaggerfallTerrainMaps.Heights + origin + (row << 8) + column] & 0x7F) == 3)
                    {
                        counts[slot]++;
                    }
                }
            }
        }

        return counts;
    }

    private static void Fill(DaggerfallTerrainMaps maps, int map, byte value)
    {
        maps.Memory.AsSpan(map, DaggerfallTerrainMaps.MapLength).Fill(value);
    }

    private static DaggerfallWoodsRecord Record(byte[] grid)
    {
        return new DaggerfallWoodsRecord(0, 1, 0, 302, 0, 0, new byte[12], grid);
    }

    private sealed record Expected(
        (string Heights, string Scenery, string Tiles, string Wet) Load,
        (string Heights, string Scenery, string Tiles, string Wet) Pass,
        long LoadDraws,
        long PassDraws,
        uint FinalState,
        int[] Sprites,
        int[] WaterCells);

    private const string Wet = "8c84423ed0572e0e5ac61b3c17b4cb9330d0ab43f7be4b79c05363557f139f54";

    private static readonly Expected ExpectedA = new(
        ("e7440e5a9fea1d5c26fe3480a10cd61f18da78b21eba0cd5657f4c7c8cf01c65",
            "61df9e63702c6c2fc15f2385d497b9d4413a3f4de09fff8442cd6479d4746b72",
            "a3d9a6cecd0ec9d998dc1102eaeaecf1a6a7a788b112790b072a3c297c303f6e", Wet),
        ("908176b28f3ad81508bcb9e8e08e5009b87fa824deab92725a67040e00783554",
            "0e6e97daa3ce2d7d77462b963478accc26ba9076e011ce11dd278fa21161b938",
            "a3d9a6cecd0ec9d998dc1102eaeaecf1a6a7a788b112790b072a3c297c303f6e", Wet),
        196_332, 91_087, 3_732, [6262, 2934, 6306, 6303], [161, 8873, 0, 0]);

    private static readonly Expected ExpectedB = new(
        ("097e537bc94b357b1b55483bb32a081662e583f687edf0383356c2f6c54d0d54",
            "0d7eaf2c26c3434d18b3de711339139b831895153d830ed9d69467e60426a239",
            "91702b40d11905abd728307041d6bab1c5d83989e041c1da5296b7affe21e0eb", Wet),
        ("49efd5bb7b9c258c35f35e6ce14e790b9dd23366e9b36e6005148c408e94a1c6",
            "352020f8f13cc2b1c8eec4c061470eb26654773102b32c76fea194e69c8ee1d4",
            "91702b40d11905abd728307041d6bab1c5d83989e041c1da5296b7affe21e0eb", Wet),
        196_321, 91_082, 3_024, [6299, 2920, 6283, 4118], [37, 8873, 2, 150]);
}
