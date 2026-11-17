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

    private static Slfx77.Multitool.Core.Localization.IStringCatalog English() =>
        ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
}
