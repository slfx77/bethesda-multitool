using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     What the Dialogue tab's header reads from a step's responses, always in the SOURCE's order
///     (DIALOGUE-STORY-ORDER B.5, M2): the quest of the breadcrumb (DialogueViewerHelper.ResolveHeaderQuest: under a
///     filter the first stored response's quest, else the quest tree that holds the topic), the responses the player's
///     line reads (DialogueStepRules.Draw, whose ResolvePlayerPromptText falls back to the first stored prompt), that
///     prompt's response, and the speech challenge banner's response (the first stored one whose flags say speech
///     challenge). Story order changes none of them.
/// </summary>
/// <param name="Quest">The breadcrumb's quest, or null.</param>
/// <param name="Visible">The responses the player's line reads, in the source's order.</param>
/// <param name="PromptInfo">The first stored response with a prompt (the player's line's fallback), or null.</param>
/// <param name="Challenge">The first stored response that is a speech challenge, or null.</param>
internal sealed record DialogueHeaderFacts(
    uint? Quest,
    IReadOnlyList<InfoDialogueNode> Visible,
    DialogueRecord? PromptInfo,
    InfoDialogueNode? Challenge)
{
    /// <summary>
    ///     The header's facts of <paramref name="stored" /> under <paramref name="topic" />; no quest without a
    ///     dialogue tree (<paramref name="tree" /> null), as the header draws none then.
    /// </summary>
    internal static DialogueHeaderFacts For(DialogueStoredChain stored, TopicDialogueNode topic,
        DialogueTreeResult? tree, bool hasFilter, BethesdaGame game)
    {
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentNullException.ThrowIfNull(topic);
        var quest = tree is null
            ? null
            : DialogueViewerHelper.ResolveHeaderQuest(topic, stored.ToList(), tree, hasFilter);
        var prompt = First(stored.Nodes, node => !string.IsNullOrWhiteSpace(node.Info.PromptText))?.Info;
        var challenge = First(stored.Nodes, node => StoredInfoFlags.For(node.Info, game).IsSpeechChallenge);
        return new DialogueHeaderFacts(quest, stored.Nodes, prompt, challenge);
    }

    private static InfoDialogueNode? First(IReadOnlyList<InfoDialogueNode> nodes, Func<InfoDialogueNode, bool> test)
    {
        for (var i = 0; i < nodes.Count; i++)
        {
            if (test(nodes[i]))
            {
                return nodes[i];
            }
        }

        return null;
    }
}
