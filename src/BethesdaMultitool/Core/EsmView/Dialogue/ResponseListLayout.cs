using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>What one item of a topic's response list is: a secondary label, a separator, or a response card.</summary>
internal enum ResponseListItemKind
{
    Label,
    Separator,
    Card,

    /// <summary>The quest block every shown response shares, once, under its lead-in (the item's Text).</summary>
    SharedQuestBlock
}

/// <summary>One item of a topic's response list: a label's text, or the index of the card it shows.</summary>
internal readonly record struct ResponseListItem(ResponseListItemKind Kind, string? Text = null, int Card = -1);

/// <summary>
///     The sequence of a topic's response list in the Dialogue tab. Every game but Morrowind (QUEST-DIALOGUE-UI
///     package 2): the count ("3 responses") and the cards, each card saying when it is said. Morrowind keeps the
///     list exactly as the tree drew it before package 2 (its cards show their filters): the count "N possible
///     responses (game selects based on conditions):", then each card after the first preceded by a separator and
///     "Alternative response N:". A truncated list keeps today's count text for every game. When two or more responses
///     are shown and all have the same quest block (the same planned lines: the same parts and the same states), the
///     block is shown once, under the count, and the cards show only their own lines (QUEST-DIALOGUE-UI, ruling of
///     2026-11-16 22:24); otherwise each card keeps its block. Morrowind has no quest block.
/// </summary>
internal static class ResponseListLayout
{
    internal static IReadOnlyList<ResponseListItem> Plan(int total, int shown, int maxShown, bool keepsTodaysLabels,
        IStringCatalog strings, bool sharedQuestBlock = false)
    {
        ArgumentNullException.ThrowIfNull(strings);
        var items = new List<ResponseListItem>();
        if (shown > 1)
        {
            string count;
            if (total > shown)
            {
                count = $"{total} possible responses (showing first {maxShown}):";
            }
            else if (keepsTodaysLabels)
            {
                count = $"{total} possible responses (game selects based on conditions):";
            }
            else
            {
                count = strings.Format("Dialogue_ResponseCount", total);
            }

            items.Add(Label(count));
            if (sharedQuestBlock && !keepsTodaysLabels)
            {
                items.Add(new ResponseListItem(ResponseListItemKind.SharedQuestBlock,
                    strings.GetString("Dialogue_SharedQuestBlock")));
            }
        }

        for (var i = 0; i < shown; i++)
        {
            if (keepsTodaysLabels && i > 0)
            {
                items.Add(new ResponseListItem(ResponseListItemKind.Separator));
                items.Add(Label($"Alternative response {i + 1}:"));
            }

            items.Add(new ResponseListItem(ResponseListItemKind.Card, Card: i));
        }

        return items;
    }

    /// <summary>
    ///     The quest block every shown response shares, or null: fewer than two responses, one without a quest block,
    ///     or two blocks that differ in a line's parts or state (for example the same quest whose condition holds for
    ///     one response's established speaker and is play's for another's).
    /// </summary>
    internal static IReadOnlyList<ConditionLine>? SharedQuestBlock(IReadOnlyList<ResponseWhen> shown)
    {
        ArgumentNullException.ThrowIfNull(shown);
        if (shown.Count < 2 || shown[0].QuestLineCount == 0)
        {
            return null;
        }

        var first = shown[0].QuestBlock;
        foreach (var other in shown.Skip(1))
        {
            var block = other.QuestBlock;
            if (block.Count != first.Count || !first.Zip(block).All(pair =>
                    pair.First.Truth == pair.Second.Truth && pair.First.Parts.SequenceEqual(pair.Second.Parts)))
            {
                return null;
            }
        }

        return first;
    }

    private static ResponseListItem Label(string text) => new(ResponseListItemKind.Label, text);
}
