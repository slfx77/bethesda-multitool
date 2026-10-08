using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>
///     <see cref="ArenaCityTemplate.Select" /> and <see cref="ArenaLocationRecord.Build" /> over the
///     synthetic executable, CITYDATA and TERRAIN.IMG: every field of the 56-byte record (1194:3B84)
///     and the two seeds, hand-computed.
/// </summary>
public sealed class ArenaLocationRecordTests
{
    /// <summary>Reserved list 6 of the synthetic executable (the coastal town's, 1 + 5): the single plan cell 7.</summary>
    private static readonly int[] TownReservedCells = [7];

    private static ArenaLocationRecord Build(int province, int local)
    {
        var tables = ArenaGenerationTables.Read(ArenaSyntheticExecutable.CreateLoadImage());
        var cityData = ArenaCityDataFile.Parse(ArenaSyntheticExecutable.CreateCityData(), "CITYDATA.00");
        return ArenaLocationRecord.Build(tables, cityData, ArenaSyntheticExecutable.CreateTerrain(), province, local);
    }

    [Fact]
    public void Select_PicksFamilyIndexStartAndReservedListFromTheId()
    {
        var tables = ArenaGenerationTables.Read(ArenaSyntheticExecutable.CreateLoadImage());

        // Id 9 (province 0, local 9) is a town and odd, so coastal in the synthetic list: family
        // "tco" (2 skeletons), index 9 % 2 = 1, start (13, 14), reserved list 1 + 5 = 6.
        var town = ArenaCityTemplate.Select(tables, 0, 9);
        Assert.Equal(ArenaCityType.Town, town.Type);
        Assert.True(town.Coastal);
        Assert.Equal(1, town.TemplateIndex);
        Assert.Equal("tco2.mif", town.SkeletonName);
        Assert.Equal(13 * 2 + (14 << 8), town.StartWord);
        Assert.Equal((13, 14), (town.StartColumn, town.StartRow));
        Assert.Equal(6, town.ReservedListIndex);
        Assert.Equal(TownReservedCells, town.ReservedCells);
        Assert.Equal(5, town.Dimension);

        // Id 0x52 = province 2, local 18: a village, even, inland; 82 % 5 = 2 -> "vil3.mif", list 2.
        var village = ArenaCityTemplate.Select(tables, 2, 18);
        Assert.Equal(ArenaCityType.Village, village.Type);
        Assert.False(village.Coastal);
        Assert.Equal("vil3.mif", village.SkeletonName);
        Assert.Equal(2, village.ReservedListIndex);
        Assert.Equal(4, village.Dimension);
    }

    [Fact]
    public void Build_WritesEveryFieldOfTheRecord()
    {
        var record = Build(0, 9);
        var bytes = record.Bytes;

        Assert.Equal(ArenaLocationRecord.Length, bytes.Length);
        Assert.Equal("Abcdef", record.Name);
        Assert.True(bytes[6..20].ToArray().All(b => b == 0));
        Assert.Equal("tco2.mif\0\0\0\0\0"u8.ToArray(), bytes.Slice(0x14, 13).ToArray());
        Assert.Equal(5, bytes[0x21]);
        Assert.Equal(13 * 2 + (14 << 8), BinaryPrimitives.ReadUInt16LittleEndian(bytes[0x22..]));
        Assert.Equal(0, bytes[0x24]);
        Assert.Equal(1, bytes[0x25]);
        Assert.Equal(100, record.X);
        Assert.Equal(50, record.Y);
        Assert.Equal(9, bytes[0x2A]);
        Assert.Equal(0x10, record.Visibility);

        // Rectangle (10, 20, 160, 100): scales 16000 / 320 = 50 and 10000 / 200 = 50, so
        // (100 * 50 / 100 + 10, 50 * 50 / 100 + 20) = (60, 45).
        Assert.Equal((60, 45), (record.GlobalX, record.GlobalY));
        Assert.Equal((612 - 45) & 0x1FF, record.SkyWord);
        Assert.Equal(1, record.Climate);
        Assert.Equal(0, record.ClimateFallbackStep);
        Assert.Equal(0, record.WeatherQuadrant);

        // Visibility 0x10 shifts both global coordinates left by 2 * (0x10 >> 4) = 2.
        Assert.Equal(60 << 2, BinaryPrimitives.ReadUInt16LittleEndian(bytes[0x30..]));
        Assert.Equal(45 << 2, BinaryPrimitives.ReadUInt16LittleEndian(bytes[0x32..]));
        Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(bytes[0x34..]));
        Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(bytes[0x36..]));
    }

    [Fact]
    public void Seeds_AreTheCoordinatesAndTheNameBytes()
    {
        var record = Build(0, 9);

        Assert.Equal(0x00640032u, record.CitySeed);

        // "Abcd" as a little-endian u32: 0x41 0x62 0x63 0x64.
        Assert.Equal(0x64636241u, record.WildernessSeed);
    }

    [Fact]
    public void Build_ImperialCity_UsesTheDataSegmentStartWordAndIdZero()
    {
        var record = Build(8, 0);
        var bytes = record.Bytes;

        Assert.True(record.Template.Imperial);
        Assert.Equal("Hub", record.Name);
        Assert.Equal("imperial.mif\0"u8.ToArray(), bytes.Slice(0x14, 13).ToArray());
        Assert.Equal(6, bytes[0x21]);
        Assert.Equal(0x2020, BinaryPrimitives.ReadUInt16LittleEndian(bytes[0x22..]));
        Assert.Equal(8, bytes[0x24]);
        Assert.Equal(0, bytes[0x2A]);
        Assert.Equal((110, 80), (record.GlobalX, record.GlobalY));
        Assert.Equal(4 * 8 + 1 + 2, record.WeatherQuadrant);
        Assert.Equal(80 * 8, BinaryPrimitives.ReadUInt16LittleEndian(bytes[0x34..]));
        Assert.Equal(110 * 8, BinaryPrimitives.ReadUInt16LittleEndian(bytes[0x36..]));
    }

    [Fact]
    public void Select_DungeonLocal_IsRefused()
    {
        var tables = ArenaGenerationTables.Read(ArenaSyntheticExecutable.CreateLoadImage());

        Assert.Throws<ArgumentOutOfRangeException>(() => ArenaCityTemplate.Select(tables, 0, 32));
    }
}
