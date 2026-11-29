using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     The synthetic wilderness fixture <c>synthetic-v1</c>, written here from its specification (the design of the
///     Daggerfall wilderness package, section 4.1; receipt <c>design/scripts/d08_synthetic_oracle.py</c>), each file checked
///     against the SHA-256 of the bytes FALL.EXE 1.07's own code was run on under the verifier's rig, so every expected
///     value below is the game's, not BMT's.
/// </summary>
/// <remarks>
///     <para>
///         WOODS.WLD (2,501,403 bytes): the retail header (u32 2,000,000, 1,000, 500, 0, 2,000,144, 1, 22, 2,001,168, then
///         28 zero dwords); the offset table pointing every pixel at the default record but pixels 200100 (A, NW), 200101
///         (B, NE), 201100 (C, SW) and 201101 (D, SE); the threshold block at 2,000,144 with sets 0 to 2 (3, 15, 75, 110),
///         (3, 20, 90, 110), (3, 10, 20, 60); the byte map at 2,001,168, zero but each of the four pixels' first grid byte;
///         the records from 2,501,168: default (seed 1, set 0, byte 9 = 32, grid all 50), A (seed 1,234, set 2, byte 9 = 64,
///         a hill), B (seed 77, set 0, byte 9 = 96, a coast), C (seed 5, set 1, byte 9 = 32, flat 40), D (seed 4,096, set 0,
///         byte 9 = 192, a ridge); each record a u32 seed, a u16 0, a u16 302, the set, byte 9, 12 zero bytes and 25 grid
///         bytes, row 0 north.
///     </para>
///     <para>
///         REGFLAT.BIN (1,310 bytes): 10 records of 131 bytes, i16 nature 503, 503, 510, 500, 502, 501, 504, 504, 508, -1,
///         density 50, table bytes 0xFF but +3 = 99; record 7 (climate 231) density 70 (sub_88A68 clamps it to 50) and rows
///         h 32..63 k 1..7 = FF FF 10 40 70 FF 99, h 64..95 k 1..5 = 0 0 30 60 99, h 96..127 k 1..2 = 50 99.
///     </para>
///     <para>
///         The region table (34 bytes): a 6 x 6 city (type 0) at pixel 200100, X 3,280,896, Z 9,801,729, nibbles 6, 6; a
///         type-3 1 x 1 site at pixel 201100, X 3,287,040, Z 9,775,105, nibbles 3, 3. Scenarios: S-A arrives at (100, 200),
///         S-B at (101, 201), both a fresh process (the generator seeded 1), the nature table record 7's.
///     </para>
/// </remarks>
internal static class DaggerfallTerrainFixture
{
    /// <summary>SHA-256 of <see cref="Woods" />.</summary>
    public const string WoodsSha256 = "e759ada7e8798368534151f7dbbafdec2761b2e39707454182742d81336a3900";

    /// <summary>SHA-256 of <see cref="RegFlat" />.</summary>
    public const string RegFlatSha256 = "76bac98629c54075b42c427b1fe8ab61292303798d501b7f37b3e5c3ac07d08e";

    /// <summary>SHA-256 of <see cref="MapTable" />.</summary>
    public const string MapTableSha256 = "91576a69b97221d33babc4e34a8c40947374089088864f60b17989c5a2b38d46";

    /// <summary>The region table's bytes as stored.</summary>
    public const string MapTableHex = "a40d0300001032000190956600000000008c11030000283206012895330000000000";

    /// <summary>The nature record the scenarios use (climate 231).</summary>
    public const int NatureRecord = 7;

    private const int RecordsStart = 2_001_168 + DaggerfallWoodsFile.RetailPixelCount;

    private static readonly (int Pixel, uint Seed, byte Set, byte Noise, byte[] Grid)[] Pixels =
    [
        (200100, 1234, 2, 64, [10, 12, 14, 12, 10, 12, 20, 30, 20, 12, 14, 30, 45, 30, 14, 12, 20, 30, 20, 12, 10, 12, 14, 12, 10]),
        (200101, 77, 0, 96, [1, 1, 6, 14, 20, 1, 2, 8, 16, 22, 2, 3, 9, 18, 24, 1, 2, 7, 15, 21, 1, 1, 5, 13, 19]),
        (201100, 5, 1, 32, Enumerable.Repeat((byte)40, 25).ToArray()),
        (201101, 4096, 0, 192, [30, 40, 50, 60, 70, 35, 45, 55, 65, 75, 40, 50, 60, 70, 80, 35, 45, 55, 65, 75, 30, 40, 50, 60, 70])
    ];

    private static readonly Lazy<byte[]> WoodsBytes = new(BuildWoods);

    /// <summary>A scenario: where the player arrives.</summary>
    /// <param name="Name">The golden table's name.</param>
    /// <param name="Column">The arrival pixel's column.</param>
    /// <param name="Row">The arrival pixel's row.</param>
    public sealed record Scenario(string Name, int Column, int Row);

    /// <summary>S-A: the arrival at the block's north-west pixel (build order slots 0, 1, 2, 3).</summary>
    public static Scenario ScenarioA { get; } = new("S-A_arrive_NW_100_200", 100, 200);

    /// <summary>S-B: the arrival at the block's south-east pixel (build order slots 3, 2, 1, 0).</summary>
    public static Scenario ScenarioB { get; } = new("S-B_arrive_SE_101_201", 101, 201);

    /// <summary>WOODS.WLD (see the type remarks), checked against <see cref="WoodsSha256" />.</summary>
    /// <returns>A copy of the bytes.</returns>
    public static byte[] Woods()
    {
        return (byte[])WoodsBytes.Value.Clone();
    }

    /// <summary>The parsed <see cref="Woods" />.</summary>
    /// <returns>The file.</returns>
    public static DaggerfallWoodsFile WoodsFile()
    {
        return DaggerfallWoodsFile.Parse(WoodsBytes.Value, "WOODS.WLD");
    }

    /// <summary>REGFLAT.BIN (see the type remarks), checked against <see cref="RegFlatSha256" />.</summary>
    /// <returns>The bytes.</returns>
    public static byte[] RegFlat()
    {
        var bytes = new byte[10 * DaggerfallRegFlatFile.RecordLength];
        short[] nature = [503, 503, 510, 500, 502, 501, 504, 504, 508, -1];
        for (var i = 0; i < 10; i++)
        {
            var record = bytes.AsSpan(i * DaggerfallRegFlatFile.RecordLength, DaggerfallRegFlatFile.RecordLength);
            BinaryPrimitives.WriteInt16LittleEndian(record, nature[i]);
            record[2] = 50;
            record[3..].Fill(0xFF);
            record[3] = 99;
            if (i != NatureRecord)
            {
                continue;
            }

            record[2] = 70;
            byte[] row1 = [0xFF, 0xFF, 10, 40, 70, 0xFF, 99];
            byte[] row2 = [0, 0, 30, 60, 99];
            byte[] row3 = [50, 99];
            row1.CopyTo(record[(3 + 32)..]);
            row2.CopyTo(record[(3 + 64)..]);
            row3.CopyTo(record[(3 + 96)..]);
        }

        AssertSha256(bytes, RegFlatSha256, "REGFLAT.BIN");
        return bytes;
    }

    /// <summary>The parsed <see cref="RegFlat" />.</summary>
    /// <returns>The file.</returns>
    public static DaggerfallRegFlatFile RegFlatFile()
    {
        return DaggerfallRegFlatFile.Parse(RegFlat(), DaggerfallRegFlatFile.FileName);
    }

    /// <summary>The scenarios' nature table: record 7's, its density clamped to 50 (first bytes 50, 99, 0xFF).</summary>
    /// <returns>The 129 bytes.</returns>
    public static byte[] NatureTable()
    {
        return RegFlatFile().NatureTable(NatureRecord);
    }

    /// <summary>The region table's bytes, checked against <see cref="MapTableSha256" />.</summary>
    /// <returns>The 34 bytes.</returns>
    public static byte[] MapTable()
    {
        var bytes = Convert.FromHexString(MapTableHex);
        AssertSha256(bytes, MapTableSha256, "MAPTABLE");
        return bytes;
    }

    /// <summary>
    ///     The region table as BMT holds it: the two locations parsed by the MAPS.BSA reader from records whose MAPTABLE
    ///     entries are <see cref="MapTable" />'s, in table order.
    /// </summary>
    /// <returns>The city (pixel 200100), then the site (pixel 201100).</returns>
    public static IReadOnlyList<DaggerfallLocation> RegionTable()
    {
        var table = MapTable();
        return Region(
            DaggerfallMapsFixture.Make("Synthetic City", 100 * 128 + 64, (499 - 200) * 128 + 64, 0, 300,
                tableEntry: table[..17]),
            DaggerfallMapsFixture.Make("Synthetic Site", 100 * 128 + 64, (499 - 201) * 128 + 64, 3, 301,
                tableEntry: table[17..]));
    }

    /// <summary>Parses locations into one region (index 5) through the MAPS.BSA reader.</summary>
    /// <param name="locations">The fixture locations, in table order.</param>
    /// <returns>The parsed locations.</returns>
    public static IReadOnlyList<DaggerfallLocation> Region(params DaggerfallMapsFixture.Location[] locations)
    {
        return DaggerfallMapsFile.ParseRegion(5, DaggerfallMapsFixture.Names(locations),
            DaggerfallMapsFixture.Table(locations), DaggerfallMapsFixture.Exteriors(locations),
            DaggerfallMapsFixture.Dungeons(locations)).Locations;
    }

    /// <summary>A 17-byte MAPTABLE entry as FALL.EXE reads it.</summary>
    /// <param name="pixel">The pixel index (dword +0).</param>
    /// <param name="x">X (dword +4 &amp; 0x1FFFFFF).</param>
    /// <param name="type">The location type (dword +4 bits 25 to 29).</param>
    /// <param name="z">Z (dword +8 &amp; 0xFFFFFF).</param>
    /// <param name="widthNibble">Byte 11's low nibble.</param>
    /// <param name="heightNibble">Byte 11's high nibble.</param>
    /// <returns>The entry.</returns>
    public static byte[] Entry(int pixel, int x, int type, int z, int widthNibble, int heightNibble)
    {
        var entry = new byte[17];
        BinaryPrimitives.WriteInt32LittleEndian(entry, pixel);
        BinaryPrimitives.WriteUInt32LittleEndian(entry.AsSpan(4), ((uint)x & 0x1FF_FFFF) | ((uint)type << 25));
        BinaryPrimitives.WriteUInt32LittleEndian(entry.AsSpan(8),
            ((uint)z & 0xFF_FFFF) | ((uint)widthNibble << 24) | ((uint)heightNibble << 28));
        return entry;
    }

    /// <summary>The SHA-256 of a span, lower-case hex.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The digest.</returns>
    public static string Sha256(ReadOnlySpan<byte> bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    private static byte[] BuildWoods()
    {
        var bytes = new byte[RecordsStart + DaggerfallWoodsFile.RecordLength * (1 + Pixels.Length)];
        uint[] header = [2_000_000, 1000, 500, 0, 2_000_144, 1, 22, 2_001_168];
        for (var i = 0; i < header.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4 * i), header[i]);
        }

        var position = RecordsStart;
        WriteRecord(bytes, position, 1, 0, 32, Enumerable.Repeat((byte)50, 25).ToArray());
        var defaultOffset = (uint)position;
        position += DaggerfallWoodsFile.RecordLength;
        var offsets = new Dictionary<int, uint>();
        foreach (var (pixel, seed, set, noise, grid) in Pixels)
        {
            WriteRecord(bytes, position, seed, set, noise, grid);
            offsets.Add(pixel, (uint)position);
            position += DaggerfallWoodsFile.RecordLength;
        }

        for (var i = 0; i < DaggerfallWoodsFile.RetailPixelCount; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(DaggerfallWoodsFile.HeaderLength + 4 * i),
                offsets.GetValueOrDefault(i, defaultOffset));
        }

        byte[][] sets = [[3, 15, 75, 110], [3, 20, 90, 110], [3, 10, 20, 60]];
        for (var k = 0; k < sets.Length; k++)
        {
            sets[k].CopyTo(bytes, 2_000_144 + 4 * k);
        }

        foreach (var (pixel, _, _, _, grid) in Pixels)
        {
            bytes[2_001_168 + pixel] = grid[0];
        }

        AssertSha256(bytes, WoodsSha256, "WOODS.WLD");
        return bytes;
    }

    private static void WriteRecord(byte[] bytes, int position, uint seed, byte set, byte noise, byte[] grid)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(position), seed);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(position + 6), 302);
        bytes[position + 8] = set;
        bytes[position + 9] = noise;
        grid.CopyTo(bytes, position + DaggerfallWoodsFile.CellDataSkip);
    }

    private static void AssertSha256(byte[] bytes, string expected, string what)
    {
        Assert.True(Sha256(bytes) == expected, $"the synthetic {what} is not the bytes FALL.EXE was run on");
    }
}
