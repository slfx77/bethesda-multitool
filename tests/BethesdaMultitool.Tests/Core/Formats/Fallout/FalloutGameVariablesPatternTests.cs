using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Formats.Fallout;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout;

/// <summary>
///     Bounds for <see cref="FalloutGameVariables" />'s declaration pattern: the tail after the value is rewritten
///     from <c>\s*;?\s*</c> to <c>\s*(?:;\s*)?</c>, so no two whitespace loops can share a run and the pattern stays
///     linear in the line length, while every line keeps the result the old pattern gave (the optional semicolon
///     included). Every expected value is a hand walk of the old pattern; the differential check runs the old text
///     on the backtracking engine, on the short rows only.
/// </summary>
public sealed class FalloutGameVariablesPatternTests
{
    private const string OldDeclarationText =
        @"^\s*(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*:=\s*(?<value>-?\d+)\s*;?\s*$";

    private const string NewDeclarationText =
        @"^\s*(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*:=\s*(?<value>-?\d+)\s*(?:;\s*)?$";

    // The old GeneratedRegex had no options and no timeout. The timeout only stops a runaway oracle: the oracle
    // never sees a large input.
    private static readonly TimeSpan OracleTimeout = TimeSpan.FromSeconds(1);

    // Every group of both patterns: the new group is non-capturing, so the names and numbers are the old ones.
    private static readonly string[] GroupNames = ["0", "name", "value"];

    // Catches: the old ambiguous text put back (\s*;?\s*), or any other edit to the attribute text.
    [Fact]
    public void Declaration_pattern_holds_the_unambiguous_text()
    {
        Assert.Equal(NewDeclarationText, FalloutGameVariables.DeclarationPattern().ToString());
    }

    // Rows G1 to G13 of the design (section 2.4). Each input is the code part Parse passes (the line cut at its
    // first "//"); G1, G2, G3, G7, G12 and G13 are the code parts of FalloutGameVariablesTests' own lines, spaces
    // counted. Catches, per row: G3 a rewrite that requires the semicolon (the five retail declarations without
    // one); G6 a value group that loses the minus sign; G8 a rewrite that drops the whitespace before the
    // semicolon (the old pattern accepts "A:=1 ;"); G10 tabs not read as whitespace; G4, G9 and G11 a rewrite that
    // loosens the line (an empty line, a second semicolon, trailing text). Every row also checks every group
    // against the old engine.
    [Theory]
    [InlineData("Only_Once            := 0;    ", true, "Only_Once", "0")] // G1
    [InlineData("GOOD_MONSTER              :=0;       ", true, "GOOD_MONSTER", "0")] // G2
    [InlineData("BAD_MONSTER               :=0        ", true, "BAD_MONSTER", "0")] // G3, no semicolon
    [InlineData("", false, "", "")] // G4, the code part of "// not_a_var := 5;"
    [InlineData("Real_Var := 7;   ", true, "Real_Var", "7")] // G5
    [InlineData("X := -1;", true, "X", "-1")] // G6
    [InlineData("CHILD_KILLER_SHADY        :=0;       ", true, "CHILD_KILLER_SHADY", "0")] // G7
    [InlineData("A:=1 ;", true, "A", "1")] // G8, space before the semicolon
    [InlineData("A:=1;;", false, "", "")] // G9
    [InlineData("\tVAR\t:=\t5;\t", true, "VAR", "5")] // G10, tabs
    [InlineData("A:=1 x", false, "", "")] // G11
    [InlineData("Guard_Dead           := 1;    ", true, "Guard_Dead", "1")] // G12
    [InlineData("ARTIFACT_DISK             :=0;       ", true, "ARTIFACT_DISK", "0")] // G13
    public void Declaration_pattern_keeps_the_old_results(
        string code,
        bool expectedMatch,
        string expectedName,
        string expectedValue)
    {
        var match = FalloutGameVariables.DeclarationPattern().Match(code);

        Assert.Equal(expectedMatch, match.Success);
        if (expectedMatch)
        {
            Assert.Equal(0, match.Index);
            Assert.Equal(code.Length, match.Length);
            Assert.Equal(expectedName, match.Groups["name"].Value);
            Assert.Equal(expectedValue, match.Groups["value"].Value);
        }

        AssertAgreesWithOldEngine(code);
    }

    // Large non-matching lines, straight on the pattern. Row 1 is the design's (2.4): no semicolon, so the old
    // \s*;?\s* splits one run of 100,000 spaces between two loops in every way before failing. Row 2 has a
    // semicolon in the middle of the run, which reaches the new group's own inner loop. The guard runs first.
    // Catches: the old literal put back fails the guard in microseconds instead of stalling the suite; a
    // rewrite that accepted the line would fail the result.
    [Theory]
    [InlineData(100_000, -1)] // "A:=1" + 100,000 spaces + "x"
    [InlineData(50_000, 50_000)] // "A:=1" + 50,000 spaces + ";" + 50,000 spaces + "x"
    public void Declaration_pattern_refuses_a_long_line_of_spaces(int spacesBefore, int spacesAfterSemicolon)
    {
        Assert.Equal(NewDeclarationText, FalloutGameVariables.DeclarationPattern().ToString());

        var code = spacesAfterSemicolon < 0
            ? "A:=1" + new string(' ', spacesBefore) + "x"
            : "A:=1" + new string(' ', spacesBefore) + ";" + new string(' ', spacesAfterSemicolon) + "x";
        Assert.Equal(spacesAfterSemicolon < 0 ? 100_005 : 100_006, code.Length);

        Assert.False(FalloutGameVariables.DeclarationPattern().Match(code).Success);
    }

    // The design's malformed row through Parse (section 2.4): the long line, then "B:=2;". Parse skips the long
    // line and reads B as the first declaration, at index 0, as before. The guard runs first. Catches: the old
    // literal put back fails the guard instead of stalling; a Parse that stopped at the first unmatched line, or a
    // pattern that took the long line as A, would not leave exactly B at index 0.
    [Fact]
    public void Parse_skips_a_long_line_of_spaces_and_reads_the_next_declaration()
    {
        Assert.Equal(NewDeclarationText, FalloutGameVariables.DeclarationPattern().ToString());

        var longLine = "A:=1" + new string(' ', 100_000) + "x";
        Assert.Equal(100_005, longLine.Length);

        var vars = FalloutGameVariables.Parse(longLine + "\nB:=2;\n", "T.GAM");

        Assert.Equal(FalloutVariableScope.Unspecified, vars.Scope);
        var variable = Assert.Single(vars.Variables);
        Assert.Equal(0, variable.Index);
        Assert.Equal("B", variable.Name);
        Assert.Equal(2, variable.Value);
        Assert.Equal(string.Empty, variable.Comment);
    }

    private static void AssertAgreesWithOldEngine(string code)
    {
        var oracle = new Regex(OldDeclarationText, RegexOptions.None, OracleTimeout);
        var expected = oracle.Match(code);
        var actual = FalloutGameVariables.DeclarationPattern().Match(code);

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
