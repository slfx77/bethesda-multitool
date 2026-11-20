using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     What the Dialogue tab's footer and an opened row read of the topics a step's responses unlock, always in the
///     SOURCE's order (DIALOGUE-STORY-ORDER B.5, M2): each unlocked topic once (DialogueViewerHelper.
///     CollectUnlockedTopics, follow-up responses included) with the response its button starts from, the first STORED
///     response that adds it (null when only a follow-up adds it: the button then starts from the topic's first
///     response, as before). Story order changes neither.
/// </summary>
internal static class DialogueFooterFacts
{
    /// <summary>The unlocked topics of <paramref name="stored" />, each with its source response or null.</summary>
    internal static List<(TopicDialogueNode Topic, InfoDialogueNode? Source)> UnlockedTopics(
        DialogueStoredChain stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        var result = new List<(TopicDialogueNode Topic, InfoDialogueNode? Source)>();
        foreach (var (_, added) in DialogueViewerHelper.CollectUnlockedTopics(stored.Nodes))
        {
            InfoDialogueNode? source = null;
            foreach (var node in stored.Nodes)
            {
                if (node.AddedTopics.Exists(topic => topic.TopicFormId == added.TopicFormId))
                {
                    source = node;
                    break;
                }
            }

            result.Add((added, source));
        }

        return result;
    }
}
