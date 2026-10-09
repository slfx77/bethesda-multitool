using BethesdaMultitool.Core.Formats.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     GAME.EXE's BSI.BSA lookup (<see cref="BattlespireBsiLookup" />) pinned against the rule as read off
///     <c>sub_73FC8</c>, <c>sub_2E199</c> and <c>sub_2E30C</c> (verified 2026-10-09), each expectation worked out by hand
///     from that reading rather than from the matcher: the pattern a stem asks for, the FIRST entry in file order it
///     matches, case folding, the <c>.BSI</c> that must follow the stem, the star that never backtracks, and the end of
///     the pattern as a match.
/// </summary>
public sealed class BattlespireBsiLookupTests
{
    /// <summary>The retail shadowing shape: GOLD00.BSI precedes GOLD.BSI, so the stem gold takes GOLD00.</summary>
    private static readonly string[] ShadowedDirectory = ["ADR.TXT", "GOLD00.BSI", "GOLD.BSI", "GOLD01.BSI"];

    /// <summary>The control: the exact name first, which then answers.</summary>
    private static readonly string[] ExactFirstDirectory = ["ADR.TXT", "GOLD.BSI", "GOLD00.BSI"];

    /// <summary>Names the stem strut0 must not match: another extension, a shorter name, a name it does not open, a backtrack.</summary>
    private static readonly string[] NoMatchDirectory = ["STRUT01.TXT", "STRUT.BSI", "XSTRUT01.BSI", "STRUT0.X.BSI"];

    [Theory]
    [InlineData("strut0", "STRUT0*.BSI")]
    [InlineData("wall35", "WALL35*.BSI")]
    [InlineData("~_#", "~_#*.BSI")]
    public void ThePattern_IsTheUpperCasedStemThenStarDotBsi(string stem, string expected)
    {
        Assert.Equal(expected, BattlespireBsiLookup.PatternFor(stem));
        Assert.True(BattlespireBsiLookup.IsPattern(expected));
        Assert.False(BattlespireBsiLookup.IsPattern(BattlespireBsiLookup.ExactNameFor(stem)));
    }

    /// <summary>
    ///     STRUT01 and STRUT0: the star takes "1" or nothing. Lower and mixed case: <c>sub_2E30C</c> upper-cases the
    ///     record's name and <c>sub_2E199</c> the pattern. STRUT01.TXT: <c>.BSI</c> must follow the stem. STRUT and
    ///     XSTRUT01: the stem must open the name whole. STRUT0.X.BSI: the star stops at the FIRST '.', and "X.B" is not
    ///     "BSI" (no backtracking). STRUT01.BSIX: the end of the pattern is a match whatever the name still holds
    ///     (0x2E327 to 0x2E3D5). STRUT0: the star finds no '.' before the name ends.
    /// </summary>
    [Theory]
    [InlineData("STRUT01.BSI", true)]
    [InlineData("STRUT0.BSI", true)]
    [InlineData("strut01.bsi", true)]
    [InlineData("Strut09.Bsi", true)]
    [InlineData("STRUT01.TXT", false)]
    [InlineData("STRUT.BSI", false)]
    [InlineData("XSTRUT01.BSI", false)]
    [InlineData("STRUT0.X.BSI", false)]
    [InlineData("STRUT01.BSIX", true)]
    [InlineData("STRUT0", false)]
    public void TheMatcher_ReadsLikeSub2E30C(string name, bool expected)
    {
        Assert.Equal(expected, BattlespireBsiLookup.Matches("STRUT0*.BSI", name));
    }

    [Theory]
    [InlineData("WALL?5*.BSI", "WALL35.BSI", true)]
    [InlineData("WALL?5*.BSI", "WALL3.BSI", false)]
    [InlineData("*.BSI", "ADR.TXT", false)]
    [InlineData("*.BSI", "TERR05.BSI", true)]
    [InlineData("WALL*", "WALL35.BSI", true)]
    public void AQuestionMarkSkipsOne_AndAFinalStarTakesTheRest(string pattern, string name, bool expected)
    {
        Assert.Equal(expected, BattlespireBsiLookup.Matches(pattern, name));
    }

    [Fact]
    public void FindFirst_TakesTheFirstEntryInFileOrder_SoAnEarlierLongerNameShadowsTheExactOne()
    {
        var gold = BattlespireBsiLookup.PatternFor("gold");
        Assert.Equal(1, BattlespireBsiLookup.FindFirst(ShadowedDirectory, gold));
        Assert.Equal(BattlespireBsiMatch.Prefix, BattlespireBsiLookup.Classify("gold", ShadowedDirectory[1]));

        // Control: with the exact name first, the exact name answers and is classified exact (in any case).
        Assert.Equal(1, BattlespireBsiLookup.FindFirst(ExactFirstDirectory, gold));
        Assert.Equal(BattlespireBsiMatch.Exact, BattlespireBsiLookup.Classify("gold", ExactFirstDirectory[1]));
        Assert.Equal(BattlespireBsiMatch.Exact, BattlespireBsiLookup.Classify("gold", "gold.bsi"));
    }

    [Fact]
    public void FindFirst_IsMinusOne_WhenNoEntryMatches()
    {
        Assert.Equal(-1, BattlespireBsiLookup.FindFirst(NoMatchDirectory, BattlespireBsiLookup.PatternFor("strut0")));
    }

    [Fact]
    public void ALookup_DescribesItsRule_SoAPrefixMatchIsNeverSilent()
    {
        var prefix = new BattlespireTextureLookup("strut0", "STRUT01.BSI", BattlespireBsiMatch.Prefix);
        Assert.Equal("STRUT0*.BSI", prefix.Pattern);
        Assert.Equal("prefix", prefix.MatchLabel);
        Assert.StartsWith("strut0: STRUT0*.BSI -> STRUT01.BSI (prefix", prefix.Describe(), StringComparison.Ordinal);

        var unresolved = new BattlespireTextureLookup("hand00", null, BattlespireBsiMatch.Unresolved);
        Assert.Equal("unresolved", unresolved.MatchLabel);
        Assert.Contains("HAND00*.BSI matches no BSI.BSA entry", unresolved.Describe(), StringComparison.Ordinal);
        Assert.Contains("0xFFFE", unresolved.Describe(), StringComparison.Ordinal);
    }
}
