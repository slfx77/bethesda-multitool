using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Formats.Redguard;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     Bounds for <see cref="RedguardWorldIni" />'s two key patterns: the lazy value group <c>(.*?)\s*$</c> is
///     rewritten to the greedy <c>((?:\S(?:.*\S)?)?)\s*$</c>, which starts and ends on a non-whitespace character,
///     so no whitespace run is shared by two loops and the work stays linear on one line (all Parse passes), while
///     every line keeps the result the old pattern gave. Every expected value is a hand walk of the old pattern;
///     the differential check runs the old text on the backtracking engine, on the short rows only.
/// </summary>
public sealed class RedguardWorldIniPatternTests
{
    private const string OldIndexedKeyText = @"^([A-Za-z_0-9]+)\s*\[\s*(-?\d+)\s*\]\s*=\s*(.*?)\s*$";

    private const string NewIndexedKeyText = @"^([A-Za-z_0-9]+)\s*\[\s*(-?\d+)\s*\]\s*=\s*((?:\S(?:.*\S)?)?)\s*$";

    private const string OldPlainKeyText = @"^([A-Za-z_0-9]+)\s*=\s*(.*?)\s*$";

    private const string NewPlainKeyText = @"^([A-Za-z_0-9]+)\s*=\s*((?:\S(?:.*\S)?)?)\s*$";

    // The old GeneratedRegex had no options and no timeout. The timeout only stops a runaway oracle: the oracle
    // never sees a large input.
    private static readonly TimeSpan OracleTimeout = TimeSpan.FromSeconds(1);

    // Catches: either old lazy literal put back, or any other edit to either attribute text.
    [Fact]
    public void Key_patterns_hold_the_linear_text()
    {
        Assert.Equal(NewIndexedKeyText, RedguardWorldIni.IndexedKey().ToString());
        Assert.Equal(NewPlainKeyText, RedguardWorldIni.PlainKey().ToString());
    }

    // The IndexedKey rows of the design (section 2.5). Each input is a trimmed line as Parse passes it. Catches,
    // per row: R2 to R6 and R11 a value group that loses or trims part of the value (R4 the spaces around the
    // bracket and the equals sign, R6 the inner spaces of the real value shape, R11 the minus sign of the index);
    // R9 an optional value group (the "(.*\S)?" style), which reports the empty value group as not taken where
    // the old lazy group always took part; R1 and R13 a loosened line. Every row also checks every group against
    // the old engine.
    [Theory]
    [InlineData("start_world=1", false, "", "", "")] // R1
    [InlineData(@"world_map[0]=MAPS\start.rgm", true, "world_map", "0", @"MAPS\start.rgm")] // R2
    [InlineData(@"world_node_map10[1]=maps\islan010.noo", true, "world_node_map10", "1", @"maps\islan010.noo")] // R3
    [InlineData(@"world_flash_filename [ 3 ]  =  system\island.gxa", true, "world_flash_filename", "3",
        @"system\island.gxa")] // R4, RedguardWorldIniTests' line after Trim
    [InlineData("world_sunrgb[0]=255,220,200,2", true, "world_sunrgb", "0", "255,220,200,2")] // R5
    [InlineData("k[0]=-63000, 10000, -10000, 16", true, "k", "0", "-63000, 10000, -10000, 16")] // R6
    [InlineData("k[0]=", true, "k", "0", "")] // R9, empty value
    [InlineData("k[-1]=x", true, "k", "-1", "x")] // R11
    [InlineData("=x", false, "", "", "")] // R13
    [InlineData("k x", false, "", "", "")] // R13
    public void Indexed_key_pattern_keeps_the_old_results(
        string line,
        bool expectedMatch,
        string expectedKey,
        string expectedIndex,
        string expectedValue)
    {
        var match = RedguardWorldIni.IndexedKey().Match(line);

        Assert.Equal(expectedMatch, match.Success);
        if (expectedMatch)
        {
            Assert.Equal(0, match.Index);
            Assert.Equal(line.Length, match.Length);
            Assert.Equal(expectedKey, match.Groups[1].Value);
            Assert.Equal(expectedIndex, match.Groups[2].Value);
            Assert.True(match.Groups[3].Success);
            Assert.Equal(expectedValue, match.Groups[3].Value);
        }

        AssertAgreesWithOldEngine(OldIndexedKeyText, RedguardWorldIni.IndexedKey(), line);
    }

    // The PlainKey rows of the design (section 2.5). Inputs are trimmed lines as Parse passes them, except R12
    // (untrimmed, not reachable through Parse). Catches, per row: R7 a key loop that refuses the space before the
    // equals sign (a real retail key); R8 an optional value group, which reports the empty value group as not
    // taken; R10 a value that may not start with "="; R12 a value group that keeps trailing whitespace or drops
    // the inner space; R14 a value group that stops at "\r" (whitespace, but not a line end for "."); R1 and R13
    // a loosened line. Every row also checks every group against the old engine.
    [Theory]
    [InlineData("start_world=1", true, "start_world", "1")] // R1
    [InlineData("test_map_order = 0,1,2,1,3", true, "test_map_order", "0,1,2,1,3")] // R7
    [InlineData("k=", true, "k", "")] // R8, empty value
    [InlineData("k==a", true, "k", "=a")] // R10
    [InlineData("k = a b  ", true, "k", "a b")] // R12, untrimmed
    [InlineData("=x", false, "", "")] // R13
    [InlineData("k x", false, "", "")] // R13
    [InlineData("k=a\rb", true, "k", "a\rb")] // R14
    public void Plain_key_pattern_keeps_the_old_results(
        string line,
        bool expectedMatch,
        string expectedKey,
        string expectedValue)
    {
        var match = RedguardWorldIni.PlainKey().Match(line);

        Assert.Equal(expectedMatch, match.Success);
        if (expectedMatch)
        {
            Assert.Equal(0, match.Index);
            Assert.Equal(line.Length, match.Length);
            Assert.Equal(expectedKey, match.Groups[1].Value);
            Assert.True(match.Groups[2].Success);
            Assert.Equal(expectedValue, match.Groups[2].Value);
        }

        AssertAgreesWithOldEngine(OldPlainKeyText, RedguardWorldIni.PlainKey(), line);
    }

    // Rows R15 and R16 of the design (section 2.5): text with a line feed after the equals sign, which Parse never
    // passes (it splits on '\n' first). The new bound does not hold on such text, so the row asserts only that the
    // old and the new pattern both find no match. Catches: a rewrite whose language differs from the old one on
    // text that crosses a line feed (for example a value group that crosses '\n').
    [Fact]
    public void Key_patterns_and_the_old_engine_find_nothing_across_a_line_feed()
    {
        const string plainLine = "k=  \n  a\nb"; // R15
        const string indexedLine = "k[0]=  \n  a\nb"; // R16

        Assert.False(new Regex(OldPlainKeyText, RegexOptions.None, OracleTimeout).Match(plainLine).Success);
        Assert.False(RedguardWorldIni.PlainKey().Match(plainLine).Success);
        Assert.False(new Regex(OldIndexedKeyText, RegexOptions.None, OracleTimeout).Match(indexedLine).Success);
        Assert.False(RedguardWorldIni.IndexedKey().Match(indexedLine).Success);
    }

    // The design's large MATCH (section 2.5): "k=a" + 100,000 spaces + "b". The old lazy group is quadratic on a
    // match: it grows one character at a time and the trailing \s* rescans the space run each time. The guard runs
    // first. Catches: the old literal put back fails the guard in microseconds instead of stalling the suite; a
    // value group that stops at the first whitespace run or trims the inner spaces fails the result.
    [Fact]
    public void Plain_key_pattern_reads_a_long_line_whole()
    {
        Assert.Equal(NewPlainKeyText, RedguardWorldIni.PlainKey().ToString());

        var line = "k=a" + new string(' ', 100_000) + "b";
        Assert.Equal(100_004, line.Length);

        var match = RedguardWorldIni.PlainKey().Match(line);

        Assert.True(match.Success);
        Assert.Equal(100_004, match.Length);
        Assert.Equal("k", match.Groups[1].Value);
        var value = match.Groups[2].Value;
        Assert.Equal(100_002, value.Length);
        Assert.Equal('a', value[0]);
        Assert.Equal('b', value[^1]);
    }

    // The same large MATCH for IndexedKey: "k[0]=a" + 100,000 spaces + "b". Catches: as above.
    [Fact]
    public void Indexed_key_pattern_reads_a_long_line_whole()
    {
        Assert.Equal(NewIndexedKeyText, RedguardWorldIni.IndexedKey().ToString());

        var line = "k[0]=a" + new string(' ', 100_000) + "b";
        Assert.Equal(100_007, line.Length);

        var match = RedguardWorldIni.IndexedKey().Match(line);

        Assert.True(match.Success);
        Assert.Equal(100_007, match.Length);
        Assert.Equal("k", match.Groups[1].Value);
        Assert.Equal("0", match.Groups[2].Value);
        var value = match.Groups[3].Value;
        Assert.Equal(100_002, value.Length);
        Assert.Equal('a', value[0]);
        Assert.Equal('b', value[^1]);
    }

    // Both large lines through Parse: "a long WORLD.INI line is read whole, as before" (section 2.5). Parse tries
    // IndexedKey on every line and PlainKey on the "k=" line, so both guards run first. Catches: either old
    // literal put back fails its guard instead of stalling; a Parse that dropped or cut a long value fails the
    // result.
    [Fact]
    public void Parse_reads_long_lines_whole()
    {
        Assert.Equal(NewIndexedKeyText, RedguardWorldIni.IndexedKey().ToString());
        Assert.Equal(NewPlainKeyText, RedguardWorldIni.PlainKey().ToString());

        var expected = "a" + new string(' ', 100_000) + "b";
        Assert.Equal(100_002, expected.Length);

        var ini = RedguardWorldIni.Parse("[world]\r\nk=" + expected + "\r\nworld_map[0]=" + expected + "\r\n");

        Assert.Equal(expected, ini.Settings["k"]);
        var world = Assert.Single(ini.Worlds);
        Assert.Equal(0, world.Index);
        Assert.Equal(expected, world.Values["world_map"]);
    }

    private static void AssertAgreesWithOldEngine(string oldText, Regex actualPattern, string line)
    {
        var oracle = new Regex(oldText, RegexOptions.None, OracleTimeout);
        var expected = oracle.Match(line);
        var actual = actualPattern.Match(line);

        Assert.Equal(expected.Success, actual.Success);
        Assert.Equal(expected.Index, actual.Index);
        Assert.Equal(expected.Length, actual.Length);
        Assert.Equal(expected.Value, actual.Value);
        Assert.Equal(expected.Groups.Count, actual.Groups.Count);
        for (var i = 0; i < expected.Groups.Count; i++)
        {
            Assert.Equal(expected.Groups[i].Success, actual.Groups[i].Success);
            Assert.Equal(expected.Groups[i].Index, actual.Groups[i].Index);
            Assert.Equal(expected.Groups[i].Value, actual.Groups[i].Value);
        }
    }
}
