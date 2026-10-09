using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     FALL.EXE's exterior block namer and BLOCKS.BSA lookup (RE-30 and its verifier), pinned against names worked out by
///     hand from the rule: the 45-row prefix table (two TEMP rows), the 5th letter gated by the character's bit 4, the size
///     letter <c>"ALMS"[(character &gt;&gt; 5) &amp; 3]</c>, the temple rule for indices 13 and 14, "0" and the digit below 10
///     and the first two digits from 10, and the first-8-characters, first-match lookup.
/// </summary>
public sealed class DaggerfallRmbBlockNameTests
{
    /// <summary>
    ///     Each row is one slot's bytes and the name the rule gives; the retail names among them (RESIAL07, TEMPAAH0,
    ///     TEMPGAB0, WALLAA06, CUSTAA43) are BLOCKS.BSA entries the receipts list. Rivals fail named rows: a fifth letter
    ///     taken from byte +46 always would name RESIGA07 for the first, a size index (character &gt;&gt; 4) &amp; 3 would
    ///     name RESIAM07 for the second (0x2F &gt;&gt; 4 = 2), bit 7 kept would index past "ALMS" for 0x8F, and no temple case
    ///     would name TEMPAA00 for TEMPAAH0.
    /// </summary>
    [Theory]
    [InlineData(2, 7, 0x0F, 'G', "RESIAA07.RMB")]
    [InlineData(2, 7, 0x2F, 'G', "RESIAL07.RMB")]
    [InlineData(2, 7, 0x1F, 'B', "RESIBA07.RMB")]
    [InlineData(2, 7, 0x3F, 'B', "RESIBL07.RMB")]
    [InlineData(41, 6, 0x0F, 'I', "WALLAA06.RMB")]
    [InlineData(41, 4, 0x4F, 'A', "WALLAM04.RMB")]
    [InlineData(41, 12, 0x6F, 'A', "WALLAS12.RMB")]
    [InlineData(13, 0, 0x07, 'I', "TEMPAAH0.RMB")]
    [InlineData(14, 0, 0x07, 'I', "TEMPAAH0.RMB")]
    [InlineData(13, 0, 0x11, 'G', "TEMPGAB0.RMB")]
    [InlineData(13, 25, 0x02, 'A', "TEMPAAC2.RMB")]
    [InlineData(0, 123, 0x8F, 'A', "TVRNAA12.RMB")]
    [InlineData(40, 43, 0x0F, 'D', "CUSTAA43.RMB")]
    [InlineData(44, 9, 0x00, 'A', "WITCAA09.RMB")]
    [InlineData(23, 0, 0x0F, 'A', "GRVEAA00.RMB")]
    public void Build_WritesTheNameFallExeWrites(byte index, byte number, byte character, char letter, string expected)
    {
        Assert.Equal(expected, DaggerfallRmbBlockName.Build(index, number, character, (byte)letter));
        Assert.Null(DaggerfallRmbBlockName.Refusal(index, character, (byte)letter));
    }

    /// <summary>
    ///     The prefix table is the executable's: 45 rows, TEMP at 13 and 14, GRVE at 23 and CUST at 40 (the two indices the
    ///     earlier constraint solve forced), TVRN first and WITC last; the size letters are ALMS.
    /// </summary>
    [Fact]
    public void Prefixes_AreTheExecutablesTable()
    {
        var prefixes = DaggerfallRmbBlockName.Prefixes;

        Assert.Equal(45, prefixes.Count);
        Assert.Equal("TEMP", prefixes[13]);
        Assert.Equal("TEMP", prefixes[14]);
        Assert.Equal("PALA", prefixes[15]);
        Assert.Equal("GRVE", prefixes[23]);
        Assert.Equal("CUST", prefixes[40]);
        Assert.Equal("WALL", prefixes[41]);
        Assert.Equal("TVRN", prefixes[0]);
        Assert.Equal("WITC", prefixes[44]);
        Assert.Equal("ALMS", DaggerfallRmbBlockName.SizeLetters);
        Assert.True(DaggerfallRmbBlockName.IsTemple(14));
        Assert.False(DaggerfallRmbBlockName.IsTemple(15));
    }

    /// <summary>
    ///     An index past the table names nothing (the game does not bound it); a bit-4 slot whose letter byte is not
    ///     printable names nothing; the same slot with bit 4 clear ignores the letter and is named.
    /// </summary>
    [Fact]
    public void Build_RefusesWhatTheRuleCannotName()
    {
        Assert.Null(DaggerfallRmbBlockName.Build(45, 0, 0x0F, (byte)'A'));
        Assert.Contains("45-row", DaggerfallRmbBlockName.Refusal(45, 0x0F, (byte)'A'), StringComparison.Ordinal);
        Assert.Null(DaggerfallRmbBlockName.Build(2, 7, 0x1F, 0));
        Assert.Contains("0x00", DaggerfallRmbBlockName.Refusal(2, 0x1F, 0), StringComparison.Ordinal);
        Assert.Equal("RESIAA07.RMB", DaggerfallRmbBlockName.Build(2, 7, 0x0F, 0));
    }

    /// <summary>
    ///     The directory answers as <c>bsa_find(BLOCKS, name, 8)</c>: the first entry whose first eight characters match,
    ///     without regard to A-Z case, in directory order; a shorter entry never matches; the full name is returned as
    ///     listed. A last-match rival would return the lower-case RDI; a full-name rival would miss the request with another
    ///     extension.
    /// </summary>
    [Fact]
    public void Directory_FindsTheFirstEntryByItsFirstEightCharacters()
    {
        var directory = new DaggerfallRmbBlockDirectory(
        [
            "FOO", "TEMPA", "WALLAA06.RMB", "wallaa06.rdi", "N0000002.RDB", "N0000002.RDI", "CUSTAA43.RMB"
        ]);

        Assert.Equal(7, directory.Count);
        Assert.Equal("WALLAA06.RMB", directory.Find("WALLAA06.RMB"));
        Assert.Equal("WALLAA06.RMB", directory.Find("wallaa06.xyz"));
        Assert.Equal("N0000002.RDB", directory.Find("N0000002.RMB"));
        Assert.Equal("CUSTAA43.RMB", directory.Find("custaa43.RMB"));
        Assert.Null(directory.Find("TEMPAAH0.RMB"));
        Assert.Null(directory.Find("TEMPA"));
        Assert.Null(directory.Find("RESIAL07.RMB"));
        Assert.True(directory.Contains("custaa43.rmb"));
        Assert.False(directory.Contains("CUSTAA43"));
    }
}
