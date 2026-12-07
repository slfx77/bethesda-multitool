using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     The Dialogue search over a picker row (a quest or a speaker) and its topics: a row whose own text holds the
///     query keeps every topic, and any other row keeps the topics that match. Before it only topics were searched,
///     so typing the name of a listed quest found nothing (seen 2026-12-07 on Daggerfall's A0C00Y00).
/// </summary>
internal static class DialoguePickerSearch
{
    /// <summary>
    ///     Whether one of a row's own texts contains the query, ignoring case. A blank query matches no row.
    /// </summary>
    /// <param name="query">The search text, already trimmed.</param>
    /// <param name="rowTexts">What the row shows or is named by; a null text is skipped.</param>
    /// <returns>Whether the row itself is a match.</returns>
    internal static bool RowMatches(string? query, params string?[] rowTexts)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return false;
        }

        foreach (var text in rowTexts)
        {
            if (text?.Contains(query, StringComparison.OrdinalIgnoreCase) == true)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     The topics a quest row keeps: all of them when the quest's own text matches, else the matching ones.
    /// </summary>
    /// <param name="topics">The quest's topics, each with the lines that quest shows.</param>
    /// <param name="query">The search text, or null for none.</param>
    /// <param name="questTexts">The name the row shows and the quest's other names.</param>
    /// <returns>The topics to list under the quest; none removes the quest from the tree.</returns>
    internal static List<DialogueQuestTopic> QuestTopics(IReadOnlyList<DialogueQuestTopic> topics, string? query,
        params string?[] questTexts)
    {
        return RowMatches(query, questTexts) ? [.. topics] : DialogueQuestTopicIndex.FilterTopics(topics, query);
    }

    /// <summary>
    ///     The topics a speaker row keeps: all of them when the speaker's own text matches, else the matching ones.
    /// </summary>
    /// <param name="topics">The speaker's topics.</param>
    /// <param name="query">The search text, or null for none.</param>
    /// <param name="speakerTexts">The name the row shows and its second text.</param>
    /// <returns>The topics to list under the speaker; none removes the speaker from the tree.</returns>
    internal static List<TopicDialogueNode> SpeakerTopics(List<TopicDialogueNode> topics, string? query,
        params string?[] speakerTexts)
    {
        return RowMatches(query, speakerTexts) ? topics : DialogueMetadataBuilder.FilterTopics(topics, query);
    }
}
