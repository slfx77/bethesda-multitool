using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     QUEST-DIALOGUE-UI package 2: the sequence of a topic's response list. Morrowind keeps the sequence the tree drew
///     before the package (DialogueConversationBuilder at cfa1c38e5, lines 71-101: the count, then before each card
///     after the first a separator and "Alternative response N:"); every other game shows the count and the cards.
/// </summary>
public sealed class ResponseListLayoutTests
{
    private static readonly ResponseListItem[] MorrowindToday =
    [
        new(ResponseListItemKind.Label, "3 possible responses (game selects based on conditions):"),
        new(ResponseListItemKind.Card, Card: 0),
        new(ResponseListItemKind.Separator),
        new(ResponseListItemKind.Label, "Alternative response 2:"),
        new(ResponseListItemKind.Card, Card: 1),
        new(ResponseListItemKind.Separator),
        new(ResponseListItemKind.Label, "Alternative response 3:"),
        new(ResponseListItemKind.Card, Card: 2)
    ];

    private static readonly ResponseListItem[] OtherGames =
    [
        new(ResponseListItemKind.Label, "3 responses"),
        new(ResponseListItemKind.Card, Card: 0),
        new(ResponseListItemKind.Card, Card: 1),
        new(ResponseListItemKind.Card, Card: 2)
    ];

    private static readonly ResponseListItem[] OneCard = [new(ResponseListItemKind.Card, Card: 0)];

    /// <summary>
    ///     Morrowind's three cards, element by element, as today. Near miss: the package's new sequence for Morrowind
    ///     (no separators, no "Alternative response" labels, "3 responses").
    /// </summary>
    [Fact]
    public void Morrowind_keeps_todays_sequence()
    {
        Assert.Equal(MorrowindToday, ResponseListLayout.Plan(3, 3, 25, true, English()));
        Assert.Equal(MorrowindToday, ResponseListLayout.Plan(3, 3, 25, true, English(), sharedQuestBlock: true));
    }

    /// <summary>Every other game: "3 responses" and the cards. Near miss: today's labels kept for every game.</summary>
    [Fact]
    public void Other_games_show_the_count_and_the_cards()
    {
        Assert.Equal(OtherGames, ResponseListLayout.Plan(3, 3, 25, false, English()));
    }

    /// <summary>A truncated list keeps today's count text; one card has no count. Near miss: "30 responses".</summary>
    [Fact]
    public void Truncated_and_single_lists()
    {
        var truncated = ResponseListLayout.Plan(30, 25, 25, false, English());
        Assert.Equal("30 possible responses (showing first 25):", truncated[0].Text);
        Assert.Equal(26, truncated.Count);
        Assert.Equal(OneCard, ResponseListLayout.Plan(1, 1, 25, false, English()));
    }

    /// <summary>
    ///     P3-1: SharedLines without include is the shared quest block only (the CLI's rule); with include it also
    ///     takes a line every response has outside the block, such as a Morrowind step's Choice line, in the first
    ///     response's order. One response shares nothing. Near miss: the Choice line left on every row, or a line two
    ///     of three responses have taken as shared.
    /// </summary>
    [Fact]
    public void Shared_lines_take_the_step_choice_line()
    {
        var choice = new ConditionLine([new PhrasePart("Choice 1: \"Yes\"")], null);
        var journal = new ConditionLine([new PhrasePart("Journal MV_DeadTaxman is at 20")], null);
        var other = new ConditionLine([new PhrasePart("Dead count of Foryn Gilnith is 0")], null);
        ResponseWhen[] shown =
        [
            new([choice, journal], null, null, null, null, null),
            new([journal, choice, other], null, null, null, null, null),
            new([choice, journal], null, null, null, null, null)
        ];

        var shared = ResponseListLayout.SharedLines(shown, include: true);

        Assert.Equal(2, shared.Count);
        Assert.Same(choice, shared[0]);
        Assert.Same(journal, shared[1]);
        Assert.Empty(ResponseListLayout.SharedLines(shown, include: false));
        Assert.Empty(ResponseListLayout.SharedLines(shown[..1], include: true));
        Assert.Same(other, Assert.Single(shown[1].WithoutLines(shared).Lines));
    }

    /// <summary>
    ///     P3-MINIMAL D.5: LineKey is equal exactly when SameLine is, so the short form's counts and the shared lines
    ///     agree: lines that differ only by a link, by Raw or by their state differ; a different tooltip does not; a
    ///     text that looks like two parts joined is not the two parts. Near miss: a key of the plain text only.
    /// </summary>
    [Fact]
    public void Line_key_agrees_with_same_line()
    {
        var plain = new ConditionLine([new PhrasePart("Newheim's Flagon"), new PhrasePart(" is running")],
            ConditionTruth.False);
        ConditionLine[] lines =
        [
            plain,
            plain with { Tooltip = "another note" },
            new([new PhrasePart("Newheim's Flagon", 0x2E60), new PhrasePart(" is running")], ConditionTruth.False),
            new([new PhrasePart("Newheim's Flagon", Raw: true), new PhrasePart(" is running")], ConditionTruth.False),
            plain with { Truth = ConditionTruth.True },
            plain with { Truth = null },
            new([new PhrasePart("Newheim's Flagon is running")], ConditionTruth.False)
        ];

        // SameLine is defined by LineKey: the expected answers are pinned here, not read from either.
        Assert.True(ResponseListLayout.SameLine(lines[0], lines[1]));
        Assert.All(lines[2..], other => Assert.False(ResponseListLayout.SameLine(lines[0], other)));
        Assert.Equal(6, lines.Select(ResponseListLayout.LineKey).Distinct(StringComparer.Ordinal).Count());
    }

    private static Slfx77.Multitool.Core.Localization.IStringCatalog English() =>
        ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
}
