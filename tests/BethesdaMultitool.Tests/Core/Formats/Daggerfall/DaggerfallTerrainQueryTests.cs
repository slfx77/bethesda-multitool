using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     FALL.EXE's height query sub_14B45B / sub_14C021 (<see cref="DaggerfallTerrainQuery" />): the cell row ((Ztop - Z)
///     &gt;&gt; 8) &amp; 0xFF and column (X &gt;&gt; 8) &amp; 0xFF, the corners T[byte &amp; 0x7F] &lt;&lt; 8, the north-west
///     or south-east triangle by the sign of fz - fx, a Cramer plane in 32-bit integers and -((y + 0x80) &gt;&gt; 8). The
///     REGFLAT.BIN reader (<see cref="DaggerfallRegFlatFile" />) is pinned beside it.
/// </summary>
public sealed class DaggerfallTerrainQueryTests
{
    /// <summary>
    ///     Hand-built quads at map (row 0, column 0), corners given as height indexes in the order (north-west, north-east,
    ///     south-west, south-east) (review WR-17), at (fx, fz) inside the cell: (0, 4, 4, 0) at (64, 192) and (192, 64) give
    ///     -40; (20, 30, 25, 40) at (100, 200) -436 and at (200, 100) -468; (5, 9, 13, 2) at (128, 129) -60; flat 44 gives
    ///     -T[44] = -680; bit 7 of a corner is ignored. ⚠ Near misses: the other diagonal gives -80, -80, -419, -450, -160;
    ///     bilinear -50, -50, -429, -461, -110; the corners in the order (north-west, north-east, south-east, south-west)
    ///     -20, -60, -436, -374, -140.
    /// </summary>
    [Fact]
    public void HandBuiltQuads()
    {
        Assert.Equal(-40, Query((0, 4, 4, 0), 64, 192));
        Assert.Equal(-40, Query((0, 4, 4, 0), 192, 64));
        Assert.Equal(-436, Query((20, 30, 25, 40), 100, 200));
        Assert.Equal(-468, Query((20, 30, 25, 40), 200, 100));
        Assert.Equal(-60, Query((5, 9, 13, 2), 128, 129));
        Assert.Equal(-680, Query((44, 44, 44, 44), 10, 10));
        Assert.Equal(-436, Query((0x80 | 20, 30, 25, 40), 100, 200));
        var maps = Maps((20, 30, 25, 40));
        Assert.Equal(436, DaggerfallTerrainQuery.Height(maps, 100, DaggerfallTerrainTables.Ztop - 200));
    }

    /// <summary>
    ///     ⚑ The seven synthetic points equal FALL.EXE's sub_14B45B on S-A after the pass (receipt d08; the golden table's
    ///     query rows): -160, -280, -40, -40, -680, -1,176, -280.
    /// </summary>
    [Fact]
    public void SyntheticPoints_MatchFallExe()
    {
        var scenario = DaggerfallTerrainFixture.ScenarioA;
        var arrival = DaggerfallTerrainArrival.Run(new DaggerfallTerrainArrivalInputs(DaggerfallTerrainFixture.WoodsFile(),
            scenario.Column, scenario.Row, DaggerfallTerrainFixture.RegionTable(), DaggerfallTerrainFixture.NatureTable(),
            []), TestContext.Current.CancellationToken);
        (int X, int Z, int Y)[] points =
        [
            (3_277_100, 9_830_100, -160), (3_293_184, 9_814_016, -280), (3_316_800, 9_810_400, -40),
            (3_317_345, 9_824_845, -40), (3_299_022, 9_794_299, -680), (3_339_569, 9_767_629, -1176),
            (3_282_837, 9_824_309, -280)
        ];

        Assert.All(points, point => Assert.Equal(point.Y, DaggerfallTerrainQuery.EngineY(arrival.Maps, point.X, point.Z)));
    }

    /// <summary>
    ///     REGFLAT.BIN: 131-byte records (i16 nature archive, the density, 128 table bytes); sub_88A68 copies a record's
    ///     table with the density clamped to 50: the synthetic record 7 stores 70 and hands 50, 99, 0xFF. ⚠ Near miss: the
    ///     unclamped table starts 70. A file shorter than nine records, or not whole records, is refused.
    /// </summary>
    [Fact]
    public void DensityIsClampedTo50()
    {
        var regFlat = DaggerfallTerrainFixture.RegFlatFile();

        Assert.Equal(10, regFlat.RecordCount);
        Assert.Equal([503, 503, 510, 500, 502, 501, 504, 504, 508, -1],
            Enumerable.Range(0, 10).Select(index => (int)regFlat.NatureArchive(index)));
        Assert.Equal(70, regFlat.StoredDensity(7));
        var table = regFlat.NatureTable(7);
        Assert.Equal(DaggerfallTerrainBuilder.NatureTableLength, table.Length);
        Assert.Equal([50, 99, 0xFF], table[..3]);
        Assert.Equal(50, regFlat.NatureTable(0)[0]);
        Assert.Equal([10, 40, 70], table[(1 + 32 + 2)..(1 + 32 + 5)]);
        Assert.True(DaggerfallRegFlatFile.IsRegFlatFileName("regflat.bin"));
        Assert.Throws<InvalidDataException>(() =>
            DaggerfallRegFlatFile.Parse(DaggerfallTerrainFixture.RegFlat().AsSpan(0, 8 * 131), "REGFLAT.BIN"));
        Assert.Throws<InvalidDataException>(() =>
            DaggerfallRegFlatFile.Parse(DaggerfallTerrainFixture.RegFlat().AsSpan(0, 1309), "REGFLAT.BIN"));
    }

    private static int Query((int NorthWest, int NorthEast, int SouthWest, int SouthEast) corners, int fx, int fz)
    {
        return DaggerfallTerrainQuery.EngineY(Maps(corners), fx, DaggerfallTerrainTables.Ztop - fz);
    }

    private static DaggerfallTerrainMaps Maps((int NorthWest, int NorthEast, int SouthWest, int SouthEast) corners)
    {
        var maps = DaggerfallTerrainMaps.Fresh();
        maps.Memory.AsSpan(DaggerfallTerrainMaps.Heights, DaggerfallTerrainMaps.MapLength).Clear();
        maps.Memory[0] = (byte)corners.NorthWest;
        maps.Memory[1] = (byte)corners.NorthEast;
        maps.Memory[0x100] = (byte)corners.SouthWest;
        maps.Memory[0x101] = (byte)corners.SouthEast;
        return maps;
    }
}
