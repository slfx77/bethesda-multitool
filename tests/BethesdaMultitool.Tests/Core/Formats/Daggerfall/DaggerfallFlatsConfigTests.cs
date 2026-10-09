using System.Text;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     <see cref="DaggerfallFlatsConfig" /> on hand-written tables in the retail layout (six-line entries between blank
///     lines; FALL.EXE's loader sub_503ad and lookup sub_504d8, B5): the '?' flag the person gate tests, the '2' after it,
///     the three values, the first entry winning a repeated key, and the refusals of anything else. The retail table is
///     checked in <c>DaggerfallRmbSceneRetailTests.FlatsConfig_IsReadAsTheGameLoadsIt</c>.
/// </summary>
public sealed class DaggerfallFlatsConfigTests
{
    /// <summary>
    ///     Five entries, CRLF, as the retail file writes them: "?2" is '?' and '2', "-1" neither, "?1" '?' alone, "2" '2'
    ///     alone; the values are read as integers ("416 " with the retail file's trailing space); 182#46 is listed twice and
    ///     answers its first caption, as the game's linear search does (the last entry, which a dictionary overwritten in
    ///     file order would answer, differs); an unlisted texture answers nothing.
    /// </summary>
    [Fact]
    public void Parse_ReadsEntries_FlagsAndTheFirstOfARepeatedKey()
    {
        const string text =
            "175 0\r\nbeautiful maiden\r\n?2\r\n-2\r\n2\r\n410\r\n\r\n" +
            "176 1\r\ndark-cloaked man\r\n-1\r\n22\r\n3\r\n360\r\n\r\n" +
            "182 46 \r\nhandsome young man\r\n1\r\n18\r\n4\r\n416 \r\n\r\n" +
            "178 4\r\nman with glowing eyes\r\n?1\r\n25\r\n22\r\n368\r\n\r\n" +
            "182 46\r\nLord Woodbourne \r\n2\r\n-1\r\n7\r\n373\r\n\r\n\r\n";
        Assert.True(DaggerfallFlatsConfig.TryParse(Encoding.ASCII.GetBytes(text), out var config, out var reason), reason);

        Assert.Equal(5, config.Entries.Count);
        Assert.Equal(4, config.DistinctKeys);
        Assert.True(config.TryGet(175, 0, out var maiden));
        Assert.Equal(("beautiful maiden", true, true), (maiden.Caption, maiden.Parental, maiden.FlagTwo));
        Assert.Equal([-2, 2, 410], maiden.Values);
        Assert.Equal(22400, maiden.Key); // archive 175 << 7, record 0
        Assert.True(config.TryGet(176, 1, out var cloaked));
        Assert.Equal((false, false), (cloaked.Parental, cloaked.FlagTwo));
        Assert.True(config.TryGet(178, 4, out var eyes));
        Assert.Equal((true, false), (eyes.Parental, eyes.FlagTwo));
        Assert.True(config.TryGet(182, 46, out var first));
        Assert.Equal("handsome young man", first.Caption);
        Assert.Equal([18, 4, 416], first.Values);
        Assert.Equal(("Lord Woodbourne", false, true), (config.Entries[4].Caption, config.Entries[4].Parental,
            config.Entries[4].FlagTwo));
        Assert.False(config.TryGet(179, 0, out _));
    }

    /// <summary>The same table with LF line ends parses to the same entries.</summary>
    [Fact]
    public void Parse_TakesLfLineEnds()
    {
        const string text = "179 0\nnaked dark-haired woman\n?2\n25\n22\n368\n\n179 2\nmysterious woman\n2\n25\n22\n363\n";
        Assert.True(DaggerfallFlatsConfig.TryParse(Encoding.ASCII.GetBytes(text), out var config, out var reason), reason);
        Assert.Equal(2, config.Entries.Count);
        Assert.True(config.TryGet(179, 0, out var naked));
        Assert.True(naked.Parental);
        Assert.True(config.TryGet(179, 2, out var mysterious));
        Assert.False(mysterious.Parental);
    }

    /// <summary>
    ///     Anything outside the retail layout is refused with its reason: an entry of five lines, a key line of one number,
    ///     a value that is no integer, a record above 127, an empty file and one over the 64 KiB bound.
    /// </summary>
    [Theory]
    [InlineData("175 0\r\ncaption\r\n1\r\n25\r\n22\r\n\r\n", "5 line(s)")]
    [InlineData("175\r\ncaption\r\n1\r\n25\r\n22\r\n368\r\n\r\n", "is not an archive and a record")]
    [InlineData("175 0\r\ncaption\r\n1\r\n25\r\nx\r\n368\r\n\r\n", "is not an integer")]
    [InlineData("175 128\r\ncaption\r\n1\r\n25\r\n22\r\n368\r\n\r\n", "is not an archive and a record")]
    [InlineData("\r\n\r\n", "no entry")]
    public void Parse_RefusesWhatTheRetailLayoutIsNot(string text, string expected)
    {
        Assert.False(DaggerfallFlatsConfig.TryParse(Encoding.ASCII.GetBytes(text), out var config, out var reason));
        Assert.Null(config);
        Assert.Contains(expected, reason, StringComparison.Ordinal);
    }

    /// <summary>A file over the bound is refused before it is decoded.</summary>
    [Fact]
    public void Parse_RefusesAFileOverTheBound()
    {
        var bytes = new byte[DaggerfallFlatsConfig.MaximumBytes + 1];
        Assert.False(DaggerfallFlatsConfig.TryParse(bytes, out _, out var reason));
        Assert.Contains("bound", reason, StringComparison.Ordinal);
    }
}
