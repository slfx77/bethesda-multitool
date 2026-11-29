using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     Vectors for <see cref="DaggerfallWoodsFile" />. The synthetic file reproduces the retail
///     layout in miniature: the 144-byte header, the full 500,000-entry offset table, the
///     500,000-byte heightmap, and a handful of 47-byte cell records that every offset points
///     into — enough to pin the offsets and the sub-grid read without a 26 MB fixture.
/// </summary>
public class DaggerfallWoodsFileTests
{
    private const int TableLength = DaggerfallWoodsFile.RetailPixelCount * 4;
    private const int HeightMapOffset = DaggerfallWoodsFile.HeaderLength + TableLength;
    private const int CellsOffset = HeightMapOffset + DaggerfallWoodsFile.RetailPixelCount;
    private const int CellRecordLength = 47;

    /// <summary>Builds a file with two cell records; pixel (x=1, y=0) points at the second.</summary>
    private static byte[] BuildWoods()
    {
        var file = new byte[CellsOffset + 2 * CellRecordLength];
        var span = file.AsSpan();

        BinaryPrimitives.WriteUInt32LittleEndian(span, TableLength);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], DaggerfallWoodsFile.RetailWidth);
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], DaggerfallWoodsFile.RetailHeight);
        BinaryPrimitives.WriteUInt32LittleEndian(span[16..], HeightMapOffset); // data section 1
        BinaryPrimitives.WriteUInt32LittleEndian(span[20..], 1);
        BinaryPrimitives.WriteUInt32LittleEndian(span[24..], DaggerfallWoodsFile.CellDataSkip);
        BinaryPrimitives.WriteUInt32LittleEndian(span[28..], HeightMapOffset);

        // Every pixel's offset points at cell 0, except pixel (1, 0) which points at cell 1.
        for (var i = 0; i < DaggerfallWoodsFile.RetailPixelCount; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(
                span[(DaggerfallWoodsFile.HeaderLength + i * 4)..],
                (uint)(CellsOffset + (i == 1 ? CellRecordLength : 0)));
        }

        // Heightmap: pixel (x, y) = (x + y) & 0xFF, so positions are observable.
        for (var y = 0; y < DaggerfallWoodsFile.RetailHeight; y++)
        {
            for (var x = 0; x < DaggerfallWoodsFile.RetailWidth; x++)
            {
                file[HeightMapOffset + y * DaggerfallWoodsFile.RetailWidth + x] = (byte)((x + y) & 0xFF);
            }
        }

        // Cell 0's grid is all 9s; cell 1's grid counts 0..24 row-major.
        for (var i = 0; i < 25; i++)
        {
            file[CellsOffset + DaggerfallWoodsFile.CellDataSkip + i] = 9;
            file[CellsOffset + CellRecordLength + DaggerfallWoodsFile.CellDataSkip + i] = (byte)i;
        }

        return file;
    }

    [Fact]
    public void Constants_MatchTheRetailLayout()
    {
        Assert.Equal(144, DaggerfallWoodsFile.HeaderLength);
        Assert.Equal(500_000, DaggerfallWoodsFile.RetailPixelCount);
        Assert.Equal(22, DaggerfallWoodsFile.CellDataSkip);

        // Header + table lands exactly where the retail file's heightmap sits... minus the
        // 1,024-byte data section retail inserts between them; the offset field is authoritative.
        Assert.Equal(2_000_144, HeightMapOffset);
    }

    [Fact]
    public void Parse_ReadsTheHeightMapFromTheHeadersOffset()
    {
        var woods = DaggerfallWoodsFile.Parse(BuildWoods(), "WOODS.WLD");

        Assert.Equal(HeightMapOffset, woods.HeightMapOffset);
        Assert.Equal(DaggerfallWoodsFile.RetailPixelCount, woods.HeightMap.Length);
        Assert.Equal(0, woods.GetHeight(0, 0));
        Assert.Equal(3, woods.GetHeight(1, 2));
        Assert.Equal((999 + 499) & 0xFF, woods.GetHeight(999, 499));
    }

    [Fact]
    public void GetHeight_ClampsToTheMapEdges()
    {
        var woods = DaggerfallWoodsFile.Parse(BuildWoods(), "WOODS.WLD");

        Assert.Equal(woods.GetHeight(0, 0), woods.GetHeight(-5, -5));
        Assert.Equal(woods.GetHeight(999, 499), woods.GetHeight(5000, 5000));
    }

    [Fact]
    public void GetCellGrid_FollowsTheOffsetTableAndSkipsTheRecordHeader()
    {
        var woods = DaggerfallWoodsFile.Parse(BuildWoods(), "WOODS.WLD");

        Assert.All(woods.GetCellGrid(0, 0), v => Assert.Equal(9, v));

        var second = woods.GetCellGrid(1, 0);
        Assert.Equal(25, second.Length);
        Assert.Equal(0, second[0]);
        Assert.Equal(24, second[24]);

        // Row-major: (gx=2, gy=1) is index 7.
        Assert.Equal(7, second[1 * DaggerfallWoodsFile.CellGridSize + 2]);
    }

    [Fact]
    public void Parse_WrongDimensions_Throws()
    {
        var file = BuildWoods();
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), 999);

        Assert.Throws<InvalidDataException>(() => DaggerfallWoodsFile.Parse(file, "WOODS.WLD"));
    }

    [Fact]
    public void Parse_HeightMapOffsetPastEndOfFile_Throws()
    {
        var file = BuildWoods();
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(28), (uint)(file.Length - 10));

        Assert.Throws<InvalidDataException>(() => DaggerfallWoodsFile.Parse(file, "WOODS.WLD"));
    }

    [Fact]
    public void GetCellGrid_OffsetPastEndOfFile_Throws()
    {
        var file = BuildWoods();
        BinaryPrimitives.WriteUInt32LittleEndian(
            file.AsSpan(DaggerfallWoodsFile.HeaderLength + 2 * 4), (uint)(file.Length - 5));

        var woods = DaggerfallWoodsFile.Parse(file, "WOODS.WLD");

        Assert.Throws<InvalidDataException>(() => woods.GetCellGrid(2, 0));
    }

    [Fact]
    public void Parse_TooSmall_Throws()
    {
        Assert.Throws<InvalidDataException>(() => DaggerfallWoodsFile.Parse(new byte[1000], "WOODS.WLD"));
    }

    /// <summary>
    ///     ⚑ FALL.EXE reads the threshold block where the offset table ends (u32[0] + 0x90 = 2,000,144: sub_C31AE's seek to
    ///     u32[4] is refused by DOS, claim heights-20 and review WR-13), never at the byte map (u32[7]). The synthetic file's
    ///     u32[4] is changed to 2,000,148 to separate the two readings: set 0 is still (3, 15, 75, 110), set 3 zero, and
    ///     the declared word is kept raw. ⚠ Near misses: the u32[4] reading gives set 1 (3, 20, 90, 110) as set 0; the
    ///     byte map reading gives zeros.
    /// </summary>
    [Fact]
    public void ThresholdSetsAreReadWhereTheOffsetTableEnds()
    {
        var file = DaggerfallTerrainFixture.Woods();
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(16), 2_000_148);

        var woods = DaggerfallWoodsFile.Parse(file, "WOODS.WLD");

        Assert.Equal(2_000_144, DaggerfallWoodsFile.RetailThresholdTableOffset);
        Assert.Equal(2_000_148u, woods.DeclaredThresholdOffset);
        Assert.Equal(new DaggerfallTerrainThresholds(3, 15, 75, 110), woods.ThresholdSet(0));
        Assert.Equal(new DaggerfallTerrainThresholds(3, 20, 90, 110), woods.ThresholdSet(1));
        Assert.Equal(new DaggerfallTerrainThresholds(3, 10, 20, 60), woods.ThresholdSet(2));
        Assert.Equal(new DaggerfallTerrainThresholds(0, 0, 0, 0), woods.ThresholdSet(3));
        Assert.Equal(2_001_168, woods.HeightMapOffset);
        Assert.Equal(10, woods.GetHeight(100, 200));
        Assert.Throws<ArgumentOutOfRangeException>(() => woods.ThresholdSet(256));
    }

    /// <summary>
    ///     A pixel's 47-byte record as sub_C3301 reads it, through the offset table and never clamped: synthetic pixel
    ///     200100 (A) holds seed 1,234, word +6 302, set 2, byte 9 = 64 (amplitude 2, bias 1) and its 25 grid bytes; the
    ///     pixel index is row x 1,000 + column. ⚠ Near miss: <see cref="DaggerfallWoodsFile.GetCellGrid" />'s clamping, which
    ///     <see cref="DaggerfallWoodsFile.ReadRecord" /> does not do (index -1 throws); a record past the file's end throws.
    /// </summary>
    [Fact]
    public void ReadRecordFields()
    {
        var file = DaggerfallTerrainFixture.Woods();
        var woods = DaggerfallWoodsFile.Parse(file, "WOODS.WLD");

        var record = woods.ReadRecord(DaggerfallWoodsFile.PixelIndex(100, 200));

        Assert.Equal(200100, record.PixelIndex);
        Assert.Equal(1234u, record.Seed);
        Assert.Equal(302, record.Word6);
        Assert.Equal(2, record.ThresholdSetIndex);
        Assert.Equal((2, 1), (record.Amplitude, record.Bias));
        Assert.False(record.HasExplicitHeights);
        Assert.Equal([10, 12, 14, 12, 10], record.Grid.Span[..5].ToArray());
        Assert.Equal(25, record.Grid.Length);
        Assert.Equal(1u, woods.ReadRecord(0).Seed);
        Assert.Throws<ArgumentOutOfRangeException>(() => woods.ReadRecord(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => DaggerfallWoodsFile.PixelIndex(1000, 0));
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(DaggerfallWoodsFile.HeaderLength + 4 * 7),
            (uint)(file.Length - 20));
        var broken = DaggerfallWoodsFile.Parse(file, "WOODS.WLD");
        Assert.Throws<InvalidDataException>(() => broken.ReadRecord(7));
    }

    /// <summary>
    ///     DF-DEMO-DETECT: a file declaring 3 x 2 that tiles exactly under the retail layout (the 1996 demos' 28 x 25
    ///     shape, <see cref="DaggerfallDeclaredWorldFixture.Woods" />) parses at its own size: heights 10 y + x + 1, so
    ///     pixel (0, 1) is 11 and (1, 0) is 2 (near misses: a transposed index reads 2 and 3 there, a retail-width
    ///     index leaves the 6-byte map); GetHeight clamps to (2, 1); record 4's seed is 104 and its grid the pixel's
    ///     height 12; the threshold block is read where the 24-byte offset table ends (168), set 1 (3, 20, 90, 110);
    ///     index 6 is outside the map.
    /// </summary>
    [Fact]
    public void Parse_ADeclaredWorldThatTiles_ReadsItsOwnPixels()
    {
        var woods = DaggerfallWoodsFile.Parse(
            DaggerfallDeclaredWorldFixture.Woods(3, 2, static (x, y) => (byte)(10 * y + x + 1)), "WOODS.WLD");

        Assert.Equal(new DaggerfallWorldDimensions(3, 2), woods.Dimensions);
        Assert.Equal((3, 2, 6), (woods.Width, woods.Height, woods.PixelCount));
        Assert.False(woods.Dimensions.IsRetail);
        Assert.Equal(6, woods.HeightMap.Length);
        Assert.Equal(11, woods.GetHeight(0, 1));
        Assert.Equal(2, woods.GetHeight(1, 0));
        Assert.Equal(13, woods.GetHeight(5, 5));
        Assert.Equal(104u, woods.ReadRecord(4).Seed);
        Assert.All(woods.ReadRecord(4).Grid.ToArray(), static value => Assert.Equal(12, value));
        Assert.All(woods.GetCellGrid(1, 1), static value => Assert.Equal(12, value));
        Assert.Equal(168, woods.ThresholdTableOffset);
        Assert.Equal(168u, woods.DeclaredThresholdOffset);
        Assert.Equal(new DaggerfallTerrainThresholds(3, 20, 90, 110), woods.ThresholdSet(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => woods.ReadRecord(6));
    }

    /// <summary>
    ///     A declared size is accepted only when the file tiles exactly; each refusal names the size and the equation
    ///     it fails: one byte short or long (the length), u32[0] off by 4 (the offset table), u32[7] not u32[4] + 0x400
    ///     (the heightmap). The control is the untouched file, which parses
    ///     (<see cref="Parse_ADeclaredWorldThatTiles_ReadsItsOwnPixels" />).
    /// </summary>
    /// <param name="variant">The defect.</param>
    /// <param name="equation">Text of the equation the refusal names.</param>
    [Theory]
    [InlineData("short", "144 + 4wh + 0x400 + 48wh")]
    [InlineData("long", "144 + 4wh + 0x400 + 48wh")]
    [InlineData("table", "not 4wh = 24")]
    [InlineData("heightmap", "not u32[4] + 0x400 = 1192")]
    public void Parse_ADeclaredWorldThatDoesNotTile_IsRefusedNamingTheEquation(string variant, string equation)
    {
        var file = DaggerfallDeclaredWorldFixture.Woods(3, 2, static (x, y) => (byte)(10 * y + x + 1));
        switch (variant)
        {
            case "short":
                Array.Resize(ref file, file.Length - 1);
                break;
            case "long":
                Array.Resize(ref file, file.Length + 1);
                break;
            case "table":
                BinaryPrimitives.WriteUInt32LittleEndian(file, 28);
                break;
            default:
                BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(28), 1196);
                break;
        }

        var error = Assert.Throws<InvalidDataException>(() => DaggerfallWoodsFile.Parse(file, "WOODS.WLD"));

        Assert.Contains("3 x 2", error.Message, StringComparison.Ordinal);
        Assert.Contains(equation, error.Message, StringComparison.Ordinal);
    }
}