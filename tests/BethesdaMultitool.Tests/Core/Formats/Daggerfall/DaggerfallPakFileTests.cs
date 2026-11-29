using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     Vectors for <see cref="DaggerfallPakFile" />: a 500-entry u32 row-offset table, then rows
///     of (u16 count, u8 value) runs that must sum to exactly 1,001. Both retail overlays tile to
///     EOF under this rule (verified 2026-09-02). Since DF-DEMO-DETECT a file of another table size
///     is sized by its own table (the 1996 demos' 25 rows of 29 values).
/// </summary>
public class DaggerfallPakFileTests
{
    /// <summary>Builds a PAK whose every row is the given run list.</summary>
    private static byte[] BuildPak(IReadOnlyList<(int Count, byte Value)> runsPerRow)
    {
        var rowBytes = new List<byte>();
        foreach (var (count, value) in runsPerRow)
        {
            rowBytes.Add((byte)(count & 0xFF));
            rowBytes.Add((byte)((count >> 8) & 0xFF));
            rowBytes.Add(value);
        }

        var file = new List<byte>();
        var tableLength = DaggerfallPakFile.RetailHeight * 4;
        for (var row = 0; row < DaggerfallPakFile.RetailHeight; row++)
        {
            var offset = tableLength + row * rowBytes.Count;
            file.Add((byte)(offset & 0xFF));
            file.Add((byte)((offset >> 8) & 0xFF));
            file.Add((byte)((offset >> 16) & 0xFF));
            file.Add((byte)((offset >> 24) & 0xFF));
        }

        for (var row = 0; row < DaggerfallPakFile.RetailHeight; row++)
        {
            file.AddRange(rowBytes);
        }

        return [.. file];
    }

    [Fact]
    public void Constants_MatchTheOverlayGeometry()
    {
        // One wider than the 1,000-pixel heightmap: the last column repeats for edge lookups.
        Assert.Equal(1001, DaggerfallPakFile.RetailWidth);
        Assert.Equal(500, DaggerfallPakFile.RetailHeight);
    }

    [Fact]
    public void Parse_ExpandsRunsIntoTheRowBuffer()
    {
        var pak = DaggerfallPakFile.Parse(BuildPak([(1000, 7), (1, 9)]), "CLIMATE.PAK");

        Assert.Equal(DaggerfallPakFile.RetailWidth * DaggerfallPakFile.RetailHeight, pak.Values.Length);
        Assert.Equal(7, pak[0, 0]);
        Assert.Equal(7, pak[999, 0]);
        Assert.Equal(9, pak[1000, 0]);
        Assert.Equal(9, pak[1000, 499]);
    }

    [Fact]
    public void Parse_ManySmallRuns_SumToTheRowWidth()
    {
        var runs = new List<(int, byte)>();
        for (var i = 0; i < 1001; i++)
        {
            runs.Add((1, (byte)(i % 3)));
        }

        var pak = DaggerfallPakFile.Parse(BuildPak(runs), "POLITIC.PAK");

        Assert.Equal(0, pak[0, 0]);
        Assert.Equal(1, pak[1, 0]);
        Assert.Equal(2, pak[2, 0]);
        Assert.Equal(1000 % 3, pak[1000, 0]);
    }

    [Fact]
    public void Indexer_RejectsCoordinatesOutsideTheMap()
    {
        var pak = DaggerfallPakFile.Parse(BuildPak([(1001, 1)]), "CLIMATE.PAK");

        Assert.Throws<ArgumentOutOfRangeException>(() => pak[1001, 0]);
        Assert.Throws<ArgumentOutOfRangeException>(() => pak[0, 500]);
        Assert.Throws<ArgumentOutOfRangeException>(() => pak[-1, 0]);
    }

    [Fact]
    public void Parse_RowOverrunningItsWidth_Throws()
    {
        // 1,002 values in a 1,001-wide row.
        Assert.Throws<InvalidDataException>(() =>
            DaggerfallPakFile.Parse(BuildPak([(1000, 1), (2, 2)]), "CLIMATE.PAK"));
    }

    [Fact]
    public void Parse_ZeroLengthRun_ThrowsInsteadOfSpinning()
    {
        Assert.Throws<InvalidDataException>(() =>
            DaggerfallPakFile.Parse(BuildPak([(0, 1), (1001, 1)]), "CLIMATE.PAK"));
    }

    [Fact]
    public void Parse_RowOffsetOutsideTheFile_Throws()
    {
        var file = BuildPak([(1001, 1)]);
        file[0] = 0xFF;
        file[1] = 0xFF;
        file[2] = 0xFF;
        file[3] = 0x7F;

        Assert.Throws<InvalidDataException>(() => DaggerfallPakFile.Parse(file, "CLIMATE.PAK"));
    }

    [Fact]
    public void Parse_TruncatedRow_Throws()
    {
        var file = BuildPak([(1001, 1)]);
        Array.Resize(ref file, file.Length - 2);

        Assert.Throws<InvalidDataException>(() => DaggerfallPakFile.Parse(file, "CLIMATE.PAK"));
    }

    [Fact]
    public void Parse_TooSmallForTheRowTable_Throws()
    {
        Assert.Throws<InvalidDataException>(() => DaggerfallPakFile.Parse(new byte[100], "CLIMATE.PAK"));
    }

    /// <summary>
    ///     DF-DEMO-DETECT: a PAK whose table is not retail's 500 rows is sized by the file itself
    ///     (<see cref="DaggerfallDeclaredWorldFixture.Pak" />): 2 rows of 4 values, stored (3, 0) 9 and (0, 1) 5 in a
    ///     fill of 7. The indexer reads at the file's own size (near miss: the retail 1,001-wide index puts (0, 1) at
    ///     value 1,001, outside the 8) and refuses (4, 0).
    /// </summary>
    [Fact]
    public void Parse_AFileOfAnotherSize_IsSizedByItsOwnTable()
    {
        var pak = DaggerfallPakFile.Parse(DaggerfallDeclaredWorldFixture.Pak(4, 2, 7, (3, 0, 9), (0, 1, 5)),
            "CLIMATE.PAK");

        Assert.Equal((4, 2), (pak.Width, pak.Height));
        Assert.Equal(8, pak.Values.Length);
        Assert.Equal(new byte[] { 7, 7, 7, 9, 5, 7, 7, 7 }, pak.Values);
        Assert.Equal(9, pak[3, 0]);
        Assert.Equal(5, pak[0, 1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => pak[4, 0]);
    }

    /// <summary>
    ///     A file sized by its table is refused when it breaks the rule: rows of different widths, a table that does
    ///     not end where row 0 begins (the first offset 12 for a two-entry table, so the third "entry" is row data),
    ///     and a byte trailing the last row. The control is the untouched file
    ///     (<see cref="Parse_AFileOfAnotherSize_IsSizedByItsOwnTable" />).
    /// </summary>
    /// <param name="variant">The defect.</param>
    [Theory]
    [InlineData("widths")]
    [InlineData("table")]
    [InlineData("trailing")]
    public void Parse_AFileOfAnotherSize_ThatBreaksTheRule_IsRefused(string variant)
    {
        byte[] file = variant switch
        {
            // Row 0 holds 4 values, row 1 a run of 5.
            "widths" => [8, 0, 0, 0, 11, 0, 0, 0, 4, 0, 7, 5, 0, 7],
            // Offsets 12 and 15 for two rows: the table would end at 12, so the 4 bytes at 8 are taken for row 2.
            "table" => [12, 0, 0, 0, 15, 0, 0, 0, 0, 0, 0, 0, 4, 0, 7, 4, 0, 7],
            _ => [.. DaggerfallDeclaredWorldFixture.Pak(4, 2, 7), 0]
        };

        Assert.Throws<InvalidDataException>(() => DaggerfallPakFile.Parse(file, "CLIMATE.PAK"));
    }

    /// <summary>
    ///     A file whose first row offset is retail's 2,000 is walked as it always was, 500 rows of 1,001 values from
    ///     each row's offset: bytes after the last row are not read, so a retail-shaped file with one trailing byte
    ///     still parses, as before this change (near miss: the file-sized rule's tiling, which refuses it).
    /// </summary>
    [Fact]
    public void Parse_ARetailShapedFile_KeepsTheRetailWalk()
    {
        byte[] file = [.. BuildPak([(1001, 3)]), 0];

        var pak = DaggerfallPakFile.Parse(file, "CLIMATE.PAK");

        Assert.Equal((DaggerfallPakFile.RetailWidth, DaggerfallPakFile.RetailHeight), (pak.Width, pak.Height));
        Assert.All(pak.Values, static value => Assert.Equal(3, value));
    }

    [Fact]
    public void IsPakFileName_AcceptsOnlyTheTwoOverlays()
    {
        Assert.True(DaggerfallPakFile.IsPakFileName("CLIMATE.PAK"));
        Assert.True(DaggerfallPakFile.IsPakFileName("politic.pak"));
        Assert.False(DaggerfallPakFile.IsPakFileName("OTHER.PAK"));
    }
}