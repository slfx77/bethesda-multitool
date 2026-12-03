using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     The end line of a Dialogue step that shows no response (M6). The filter sentence ("No responses under this
///     filter.") only when the step's own topic holds responses and the filters left every one out: the filters
///     (DialogueViewerHelper.FilterInfoChain) are the only thing that leaves out a response of the step's topic.
///     Without a filter they return the whole chain, and the speaker filter falls back to its input rather than empty
///     it (DialogueViewerLogicTests.FilterInfoChain_NoFilters_ReturnsFullChain and
///     FilterInfoChain_SpeakerFilterMatchesNothing_FallsBackToChain pin both), so only the strict quest filter
///     empties a topic that holds responses. When the topic holds none, the sentence says so, whatever filter is set:
///     "This topic has no responses in the file.", and for a memory dump "This topic has no responses in the dump.",
///     a fact about the dump, not about the game (the look's "Goodbye." holds no INFO in the New Vegas masters
///     either). A reply marked "No INFO" (its topic's InfoChain is empty, as this rule reads it) therefore leads to
///     the no-responses sentence. Before DIAL-EMPTY-TOPIC-LINE the App chose the filter sentence whenever a quest or
///     speaker filter was set (look 110, build 69: the dump's "Goodbye." under the quest filter). A classic view's
///     topic that names its own line (ClassicDialogueTopic.EmptyStepKey) says that one instead of "in the file".
/// </summary>
internal static class DialogueEmptyStepLine
{
    /// <summary>The filters left out every response the topic holds.</summary>
    internal const string FilteredKey = "Dialogue_NoResponsesFiltered";

    /// <summary>The topic holds no response in the opened plugins (or install).</summary>
    internal const string NoneKey = "Dialogue_NoResponses";

    /// <summary>The memory dump holds no response of the topic.</summary>
    internal const string NoneInDumpKey = "Dialogue_NoResponsesDump";

    /// <summary>
    ///     The resource key of the end line of a step of <paramref name="topic" /> that shows no response, read from
    ///     <paramref name="order" /> (ResponseOrderSource.MemoryDump for a dump; the App's DialogueOrderSource).
    /// </summary>
    internal static string KeyFor(TopicDialogueNode topic, ResponseOrderSource order)
    {
        ArgumentNullException.ThrowIfNull(topic);
        if (topic.InfoChain.Count > 0)
        {
            return FilteredKey;
        }

        if (topic.Topic?.Classic?.EmptyStepKey is { } own)
        {
            return own;
        }

        return order == ResponseOrderSource.MemoryDump ? NoneInDumpKey : NoneKey;
    }

    /// <summary>The end line itself, in <paramref name="strings" />.</summary>
    internal static string Text(TopicDialogueNode topic, ResponseOrderSource order, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return strings.GetString(KeyFor(topic, order));
    }
}
