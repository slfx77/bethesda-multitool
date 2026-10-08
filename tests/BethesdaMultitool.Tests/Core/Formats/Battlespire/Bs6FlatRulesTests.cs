using BethesdaMultitool.Core.Formats.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     Pins GAME.EXE's BS6 FLAD rules as read from its loader (2026-10-07, verified): nine FILN tests, each a
///     length-bounded compare that folds ASCII case (<c>sub_870A9</c>), make a FLAD a marker the game never draws, and the
///     compared lengths, not the names' lengths, decide what matches (<c>restart</c> compares 6, so <c>restarX</c> is a
///     marker; <c>monster1</c> compares 8, so <c>monster</c> is not). Every expected value is read off the disassembly
///     (TestOutput/battlespire-flat-size-re-20261007-verify/dumps/v11_bs6_flat_loader.txt), never from the code under test.
/// </summary>
public sealed class Bs6FlatRulesTests
{
    /// <summary>The nine marker FILNs retail ships, and the kind each is kept under.</summary>
    [Theory]
    [InlineData("monster1", "monster1")]
    [InlineData("monster2", "monster2")]
    [InlineData("stuff", "stuff")]
    [InlineData("restart", "restart")]
    [InlineData("bstart", "bstart")]
    [InlineData("rstart", "rstart")]
    [InlineData("user", "user")]
    [InlineData("start", "start")]
    [InlineData("trigger", "trigger")]
    public void TheNineRetailMarkerFilns_AreMarkers(string fileName, string kind)
    {
        Assert.Equal(kind, Bs6FlatRules.MarkerRuleOf(fileName)?.Name);
    }

    /// <summary>The 18 FILNs GAME.EXE submits as flats (verifier census: 90 FLADs) are not markers.</summary>
    [Theory]
    [InlineData("flmw00")]
    [InlineData("flam00")]
    [InlineData("flmw01")]
    [InlineData("jaciel")]
    [InlineData("deyanira")]
    [InlineData("faydra")]
    [InlineData("rishaal")]
    [InlineData("sirran")]
    [InlineData("sumeer")]
    [InlineData("wonsh00")]
    [InlineData("xiivilai")]
    [InlineData("zenaida")]
    [InlineData("chimere")]
    [InlineData("clarentv")]
    [InlineData("dagon")]
    [InlineData("imago")]
    [InlineData("josian")]
    [InlineData("vatasha")]
    public void TheEighteenDrawnRetailFilns_AreNotMarkers(string fileName)
    {
        Assert.Null(Bs6FlatRules.MarkerRuleOf(fileName));
    }

    /// <summary>
    ///     The compared length decides, not the name: <c>restart</c> compares 6 (0x25783), <c>trigger</c> 7, <c>stuff</c>
    ///     and <c>start</c> 5, <c>monster1</c> 8 and <c>user</c> 4; a FILN shorter than the compared length never matches,
    ///     and case does not matter. A whole-name or exact-length reading fails the <c>restarX</c>, <c>stuffed</c>,
    ///     <c>users</c> and <c>STUFF</c> rows; a shortest-common-prefix reading fails <c>monster</c>.
    /// </summary>
    [Theory]
    [InlineData("restarX", "restart")]
    [InlineData("stuffed", "stuff")]
    [InlineData("starting", "start")]
    [InlineData("users", "user")]
    [InlineData("STUFF", "stuff")]
    [InlineData("Monster1b", "monster1")]
    [InlineData("triggers", "trigger")]
    [InlineData("monster", null)]
    [InlineData("monster3", null)]
    [InlineData("trigge", null)]
    [InlineData("use", null)]
    [InlineData("sta", null)]
    [InlineData("restar", "restart")]
    [InlineData("xstuff", null)]
    public void MarkerTests_CompareTheLoadersLength_FoldingAsciiCase(string fileName, string? kind)
    {
        Assert.Equal(kind, Bs6FlatRules.MarkerRuleOf(fileName)?.Name);
    }

    /// <summary>The nine tests in the loader's order with their compared lengths (0x256A0..0x2595D).</summary>
    [Fact]
    public void MarkerRules_AreTheLoadersNineTestsInOrder()
    {
        Assert.Equal(
            new (string, int)[]
            {
                ("start", 5), ("rstart", 6), ("bstart", 6), ("restart", 6), ("trigger", 7), ("stuff", 5),
                ("monster1", 8), ("monster2", 8), ("user", 4)
            },
            Bs6FlatRules.MarkerRules.Select(static rule => (rule.Name, rule.Length)));
        Assert.Equal(0x21, Bs6FlatRules.FlatObjectType);
        Assert.Equal(0x22, Bs6FlatRules.MarkerObjectType);
    }

    /// <summary>
    ///     <c>sub_870A9</c> (0x870A9..0x870FA): at most n characters, A-Z folded to lower case on both sides, equal as soon
    ///     as both strings end together; an end that meets a character is a difference.
    /// </summary>
    [Theory]
    [InlineData("abX", "abc", 2, true)]
    [InlineData("a", "abc", 2, false)]
    [InlineData("ABC", "abc", 3, true)]
    [InlineData("abc", "abc", 5, true)]
    [InlineData("abcd", "abc", 5, false)]
    [InlineData("abc", "abd", 3, false)]
    [InlineData("", "abc", 0, true)]
    public void NamesMatch_IsTheLoadersCompare(string fileName, string name, int length, bool expected)
    {
        Assert.Equal(expected, Bs6FlatRules.NamesMatch(fileName, name, length));
    }

    /// <summary>
    ///     The game-state alternates are recorded, not applied: with [0x16FFCE] set the three child sprites switch
    ///     (0x2560A, 0x25641, 0x25678) and vatasha switches in [0xDA43A] states 7 and 8 (0x255AA), where josian may be
    ///     hidden (0x25562). <c>deyani</c> is no match (deyanira compares 8).
    /// </summary>
    [Theory]
    [InlineData("jaciel", "CHILDJAC.BSI")]
    [InlineData("faydra", "CHILDFAY.BSI")]
    [InlineData("deyanira", "CHILDDEY.BSI")]
    [InlineData("vatasha", "VATCHILD.BSI")]
    [InlineData("josian", "hidden")]
    public void StateNotes_RecordTheAlternatesTheDefaultStateDoesNotDraw(string fileName, string expected)
    {
        Assert.Contains(expected, Bs6FlatRules.StateNoteOf(fileName), StringComparison.Ordinal);
    }

    /// <summary>A FILN without a game-state branch carries no note.</summary>
    [Theory]
    [InlineData("flmw00")]
    [InlineData("deyani")]
    [InlineData("rishaal")]
    public void StateNotes_AreAbsentWhereTheLoaderHasNoBranch(string fileName)
    {
        Assert.Null(Bs6FlatRules.StateNoteOf(fileName));
    }

    /// <summary>The bound image is the last one; one texel spans BHDR +22 / 256 world units.</summary>
    [Fact]
    public void BoundImageAndTexelSize_FollowTheTracedRule()
    {
        Assert.Equal(0, Bs6FlatRules.BoundImage(1));
        Assert.Equal(2, Bs6FlatRules.BoundImage(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => Bs6FlatRules.BoundImage(0));
        Assert.Equal(1f, Bs6FlatRules.WorldUnitsPerTexel(256));
        Assert.Equal(0.5f, Bs6FlatRules.WorldUnitsPerTexel(128));
        Assert.Equal(0.2578125f, Bs6FlatRules.WorldUnitsPerTexel(66));
    }
}
