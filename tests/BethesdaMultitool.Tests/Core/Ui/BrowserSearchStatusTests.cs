using System.Globalization;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     A browser tree search's words, through the application's own English resources (design P3 sections 3.3 and
///     5.2): the count under the box, the nothing-found message in the tree's area, nothing for an empty box, and the
///     first-N wording when the Records tree stops at its limit.
/// </summary>
public sealed class BrowserSearchStatusTests
{
    private static readonly CultureInfo UnitedStates = CultureInfo.GetCultureInfo("en-US");

    /// <summary>
    ///     The design's drawing: two records match "latest rumors", said under the box, nothing in the tree's area.
    ///     Near miss: "Found 2 matching records" (the window status line it replaces).
    /// </summary>
    [Fact]
    public void Matches_AreCountedUnderTheBox()
    {
        var status = For(" latest rumors ", 2, 200, BrowserSearchKind.Records);

        Assert.Equal("2 records match \"latest rumors\"", status.UnderBox);
        Assert.Null(status.InTree);
    }

    /// <summary>One match is singular. Near miss: "1 records match".</summary>
    [Fact]
    public void OneMatch_IsSingular()
    {
        Assert.Equal("1 record matches \"Frag\"", For("Frag", 1, 200, BrowserSearchKind.Records).UnderBox);
        Assert.Equal("1 topic matches \"Heirloom\"", For("Heirloom", 1, null, BrowserSearchKind.Topics).UnderBox);
    }

    /// <summary>
    ///     Nothing found is said where the rows would be, with what to try, and not under the box. Near miss: a
    ///     status "0 records match" under an empty tree.
    /// </summary>
    [Fact]
    public void NothingFound_IsSaidInTheTreeArea()
    {
        var records = For("zzz", 0, 200, BrowserSearchKind.Records);
        var topics = For("zzz", 0, null, BrowserSearchKind.Topics);

        Assert.Null(records.UnderBox);
        Assert.Equal("No records match \"zzz\". Check the spelling, or search by editor ID or form ID.",
            records.InTree);
        Assert.Null(topics.UnderBox);
        Assert.Equal("No topics match \"zzz\". Check the spelling or try fewer letters.", topics.InTree);
    }

    /// <summary>
    ///     A search the tree stopped at its limit says the first ones are shown, never a total it did not count.
    ///     Near miss: "200 records match", which is false when more match.
    /// </summary>
    [Fact]
    public void ReachedLimit_SaysTheFirstAreShown()
    {
        var status = For("a", 200, 200, BrowserSearchKind.Records);

        Assert.Equal("The first 200 records that match \"a\" are shown. Type more to narrow the search.",
            status.UnderBox);
        Assert.Equal("199 records match \"a\"", For("a", 199, 200, BrowserSearchKind.Records).UnderBox);
        Assert.Equal("1,409 topics match \"Greeting\"", For("Greeting", 1409, null, BrowserSearchKind.Topics).UnderBox);
    }

    /// <summary>An empty or blank box shows neither text, so the status line collapses.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyQuery_ShowsNothing(string? query)
    {
        var status = For(query, 5, 200, BrowserSearchKind.Records);

        Assert.Null(status.UnderBox);
        Assert.Null(status.InTree);
    }

    /// <summary>
    ///     The Dialogue tree has no limit: a limit given with its kind is ignored. Near miss: a first-N sentence for
    ///     topics, whose key the package does not have.
    /// </summary>
    [Fact]
    public void TopicsIgnoreALimit()
    {
        Assert.Equal("200 topics match \"a\"", For("a", 200, 200, BrowserSearchKind.Topics).UnderBox);
    }

    /// <summary>
    ///     A search cleared while the index builds is no longer wanted when the build returns (fix list M1): a later
    ///     request, or a box that no longer holds the query, drops it. Near miss: filtering "abc" under an empty box.
    /// </summary>
    [Fact]
    public void Requests_OnlyTheLatestForTheBoxesQueryIsWanted()
    {
        var requests = new BrowserSearchRequests();

        var abc = requests.Begin();
        Assert.True(requests.IsWanted(abc, "abc", " abc "));
        Assert.False(requests.IsWanted(abc, "abc", ""));

        var cleared = requests.Begin();
        Assert.False(requests.IsWanted(abc, "abc", "abc"));
        Assert.True(requests.IsWanted(cleared, "", null));
    }

    /// <summary>
    ///     The Records search reads a row's name, editor ID, form ID and identity, never the count words of its detail
    ///     and never a Morrowind response's topic name (fix list S2). Near misses: "used" finding every used record by
    ///     "Used 32"; an editor ID containing "used" no longer found; "latest rumors" finding the topic's responses.
    /// </summary>
    [Fact]
    public void Match_ReadsNamesNotCountWordsNorAResponsesTopic()
    {
        Assert.False(BrowserSearchMatch.Matches("used", "Frag Mine", "MineFragProjectile", "0x0001A2B3",
            "MineFragProjectile", false));
        Assert.True(BrowserSearchMatch.Matches("used", "Bottle", "UnusedBottle", "0x00000001", "UnusedBottle",
            false));
        Assert.True(BrowserSearchMatch.Matches("LATEST", "latest rumors", "latest rumors", "0x00000010",
            "0x00000010", false));
        Assert.False(BrowserSearchMatch.Matches("latest rumors", "Hmm. Was it the gossip you were after?",
            "1234567890123456789", "0x00000100", "latest rumors", true));
        Assert.True(BrowserSearchMatch.Matches("Hmm", "Hmm. Was it the gossip you were after?", "1234567890123456789",
            "0x00000100", "latest rumors", true));
        Assert.True(BrowserSearchMatch.Matches("0x0001a2", "Frag Mine", null, "0x0001A2B3", null, false));
        Assert.True(BrowserSearchMatch.Matches("REFR", "0x00012345", null, "00012345", "REFR | 120B | 100%", false));
    }

    private static BrowserSearchStatusText For(string? query, int matches, int? limit, BrowserSearchKind kind)
    {
        return BrowserSearchStatus.For(query, matches, limit, kind, ApplicationStrings.Create(UnitedStates));
    }
}
