using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Formats.Steam;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Steam;

/// <summary>
///     Bounds for <see cref="SteamDepotKeyStore" />'s key line pattern: the separator part is rewritten from
///     <c>\s*[:=]?\s*</c> to <c>\s*(?:[:=]\s*)?</c>, so no two whitespace loops can share a run and the pattern
///     stays linear in the line length, while every line keeps the result the old pattern gave. Every expected
///     value is a hand walk of the old pattern; the differential check runs the old text on the backtracking
///     engine. All keys here are synthetic (the bytes 00 to 0F, or 00 to 1F): no real depot key is used.
/// </summary>
public sealed class SteamDepotKeyLinePatternTests : IDisposable
{
    private const string OldKeyLineText =
        """^\s*"?(?<depot>\d{1,10})"?\s*[:=]?\s*"?(?<key>[0-9a-fA-F]{32})"?\s*$""";

    private const string NewKeyLineText =
        """^\s*"?(?<depot>\d{1,10})"?\s*(?:[:=]\s*)?"?(?<key>[0-9a-fA-F]{32})"?\s*$""";

    // Synthetic 16-byte key, the same one SteamInstallerTests encrypts its own fixtures with.
    private const string SyntheticKeyHex = "000102030405060708090a0b0c0d0e0f";

    // The old GeneratedRegex had no options and no timeout. The timeout only stops a runaway oracle: the oracle
    // never sees a large input.
    private static readonly TimeSpan OracleTimeout = TimeSpan.FromSeconds(1);

    // Every group of both patterns: the new group is non-capturing, so the names and numbers are the old ones.
    private static readonly string[] GroupNames = ["0", "depot", "key"];

    private readonly List<string> _tempDirs = [];

    public void Dispose()
    {
        foreach (var dir in _tempDirs)
        {
            try
            {
                Directory.Delete(dir, true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Best effort.
            }
        }
    }

    private string NewTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "sidtest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        _tempDirs.Add(dir);
        return dir;
    }

    // Catches: the old ambiguous text put back (\s*[:=]?\s*), or any other edit to the attribute text.
    [Fact]
    public void Key_line_pattern_holds_the_unambiguous_text()
    {
        Assert.Equal(NewKeyLineText, SteamDepotKeyStore.KeyLinePattern().ToString());
    }

    // Rows K1 to K10 of the design (section 2.3; K4 is two lines, so 11 rows). Catches, per row: K2 and K3 a
    // rewrite that drops a separator; K6 a rewrite that requires a separator (the old pattern accepts a line
    // with none, and the end anchor settles \d{1,10} on 5 digits, so depot 22381); K7 a rewrite that requires
    // balanced quotes; K8 a rewrite that drops the whitespace before the separator (\s* removed ahead of the
    // group); K9 tabs not read as whitespace; K4, K5 and K10 a rewrite that loosens the line (a comment, a
    // 64-digit Steam3 key cut to 32). Every row also checks every group against the old engine.
    [Theory]
    [InlineData("\"22381\"  \"000102030405060708090a0b0c0d0e0f\"", true, "22381")] // K1
    [InlineData("22381:000102030405060708090a0b0c0d0e0f", true, "22381")] // K2
    [InlineData("22381 = 000102030405060708090a0b0c0d0e0f", true, "22381")] // K3
    [InlineData("# comment", false, "")] // K4
    [InlineData("garbage line", false, "")] // K4
    [InlineData("\"22381\" \"000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f\"", false,
        "")] // K5, a synthetic 64-digit key
    [InlineData("22381000102030405060708090a0b0c0d0e0f", true, "22381")] // K6, no separator
    [InlineData("\"22381 000102030405060708090a0b0c0d0e0f", true, "22381")] // K7, unbalanced quote
    [InlineData("22381 :000102030405060708090a0b0c0d0e0f", true, "22381")] // K8, space before the colon
    [InlineData("\t\t\"22381\"\t\t\"000102030405060708090a0b0c0d0e0f\"", true, "22381")] // K9, vdf tabs
    [InlineData("// a comment line", false, "")] // K10
    public void Key_line_pattern_keeps_the_old_results(string line, bool expectedMatch, string expectedDepot)
    {
        var match = SteamDepotKeyStore.KeyLinePattern().Match(line);

        Assert.Equal(expectedMatch, match.Success);
        if (expectedMatch)
        {
            Assert.Equal(0, match.Index);
            Assert.Equal(line.Length, match.Length);
            Assert.Equal(expectedDepot, match.Groups["depot"].Value);
            Assert.Equal(SyntheticKeyHex, match.Groups["key"].Value);
        }

        AssertAgreesWithOldEngine(line);
    }

    // Large non-matching lines, straight on the pattern. Row 1 is the design's (2.3): no separator, so the old
    // \s*[:=]?\s* splits one run of 100,000 spaces between two loops in every way before failing. Row 2 has a
    // colon in the middle of the run, which the old form also splits between its loops. The guard runs first.
    // Catches: the old literal put back fails the guard in microseconds instead of stalling the suite; a
    // rewrite that accepted the line would fail the result.
    [Theory]
    [InlineData(100_000, -1)] // "1" + 100,000 spaces + "x"
    [InlineData(50_000, 50_000)] // "1" + 50,000 spaces + ":" + 50,000 spaces + "x"
    public void Key_line_pattern_refuses_a_long_line_of_spaces(int spacesBefore, int spacesAfterColon)
    {
        Assert.Equal(NewKeyLineText, SteamDepotKeyStore.KeyLinePattern().ToString());

        var line = spacesAfterColon < 0
            ? "1" + new string(' ', spacesBefore) + "x"
            : "1" + new string(' ', spacesBefore) + ":" + new string(' ', spacesAfterColon) + "x";
        Assert.Equal(spacesAfterColon < 0 ? 100_002 : 100_003, line.Length);

        Assert.False(SteamDepotKeyStore.KeyLinePattern().Match(line).Success);
    }

    // The design's malformed row through Load (section 2.3): a file holding the long line, then K2. Load skips
    // the long line and keeps the depot of K2, as before. The guard runs first. Catches: the old literal put
    // back fails the guard instead of stalling; a Load that stopped at the first unmatched line, or a pattern
    // that took the long line, would not leave exactly depot 22381 with the synthetic key.
    [Fact]
    public void Load_skips_a_long_line_of_spaces_and_keeps_the_next_key()
    {
        Assert.Equal(NewKeyLineText, SteamDepotKeyStore.KeyLinePattern().ToString());

        var longLine = "1" + new string(' ', 100_000) + "x";
        Assert.Equal(100_002, longLine.Length);
        var file = Path.Combine(NewTempDir(), "keys.txt");
        File.WriteAllLines(file, [longLine, "22381:" + SyntheticKeyHex]);

        var store = SteamDepotKeyStore.Load(file);

        var depot = Assert.Single(store.Depots);
        Assert.Equal(22381u, depot);
        Assert.Equal(Convert.FromHexString(SyntheticKeyHex), store.Find(22381));
        Assert.Null(store.Find(1));
    }

    private static void AssertAgreesWithOldEngine(string line)
    {
        var oracle = new Regex(OldKeyLineText, RegexOptions.None, OracleTimeout);
        var expected = oracle.Match(line);
        var actual = SteamDepotKeyStore.KeyLinePattern().Match(line);

        Assert.Equal(expected.Success, actual.Success);
        Assert.Equal(expected.Index, actual.Index);
        Assert.Equal(expected.Length, actual.Length);
        Assert.Equal(expected.Value, actual.Value);
        foreach (var name in GroupNames)
        {
            Assert.Equal(expected.Groups[name].Success, actual.Groups[name].Success);
            Assert.Equal(expected.Groups[name].Index, actual.Groups[name].Index);
            Assert.Equal(expected.Groups[name].Value, actual.Groups[name].Value);
        }
    }
}
