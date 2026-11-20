using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     A step's shown responses in STORY order (ours; DIALOGUE-STORY-ORDER A.2, B.5): the rows the Dialogue tab's list
///     shows and its indexes address. Made only by <see cref="Arrange" /> from a <see cref="DialogueStoredChain" />,
///     which it keeps as <see cref="Source" />; there is no way to arrange a story chain again, and
///     <c>Arrange(result.Source, ...)</c> gives the same order (M1). Each row keeps its place in the source's order.
/// </summary>
internal sealed class DialogueStoryChain
{
    private DialogueStoryChain(DialogueStoredChain source, InfoDialogueNode[] nodes, int[] storedPositions,
        StoryOrderRule? rule, bool arranged, bool notNamedKeyed)
    {
        Source = source;
        Nodes = nodes;
        StoredPositions = storedPositions;
        Rule = rule;
        Arranged = arranged;
        NotNamedKeyed = notNamedKeyed;
    }

    /// <summary>The responses in the source's order, which this chain was arranged from.</summary>
    internal DialogueStoredChain Source { get; }

    /// <summary>The responses in story order (the rows, in the list's order).</summary>
    internal IReadOnlyList<InfoDialogueNode> Nodes { get; }

    /// <summary>For each row, its place in the source's order (0 for the first).</summary>
    internal IReadOnlyList<int> StoredPositions { get; }

    /// <summary>
    ///     The game's story order, or null where the responses keep the source's order (every game but Oblivion in
    ///     STORY-OB, and a memory dump).
    /// </summary>
    internal StoryOrderRule? Rule { get; }

    /// <summary>
    ///     Whether the rule was applied: a rule, two or more rows, and at least one shown line with a key. A list with
    ///     a rule but no key keeps the source's order and says so (Dialogue_Story_Note_NoKey).
    /// </summary>
    internal bool Arranged { get; }

    /// <summary>
    ///     Whether a line whose speaker the row does not name has a key: its slice orders only its keyed lines, and the
    ///     count's note is then the first sentence alone (StoryOrderRule.StagesOnlyNoteKey).
    /// </summary>
    internal bool NotNamedKeyed { get; }

    /// <summary>
    ///     The story order of <paramref name="stored" />: each response's key on its own quest's stages (<see
    ///     cref="StageKey" />, the INFO's quest, the scale from <paramref name="scales" />), its speaker as the row
    ///     shows it (the INFO's speaker FormID; none: not named), then <see cref="StoryOrder.Arrange" /> with the
    ///     game's rule (<see cref="StoryOrderRules.For" />). A game without a rule, a memory dump and a big-endian
    ///     (Xbox 360) master, whose stages are not read (QuestStageScales.BigEndianQuests), keep the source's order.
    /// </summary>
    internal static DialogueStoryChain Arrange(DialogueStoredChain stored, QuestStageScales scales, BethesdaGame game,
        bool memoryDump = false)
    {
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentNullException.ThrowIfNull(scales);
        var nodes = stored.Nodes;
        // A memory dump keeps the order it held; a big-endian (Xbox 360) master's stages are not read (A2).
        var rule = memoryDump || scales.BigEndianQuests ? null : StoryOrderRules.For(game);
        int[] order;
        var arranged = false;
        var notNamedKeyed = false;
        if (rule is null)
        {
            order = [.. Enumerable.Range(0, nodes.Count)];
        }
        else
        {
            var items = new StoryItem[nodes.Count];
            for (var i = 0; i < items.Length; i++)
            {
                var info = nodes[i].Info;
                var quest = info.QuestFormId is > 0 ? info.QuestFormId : null;
                var key = StageKey.For(info, quest, scales.For(quest), game).Value;
                items[i] = new StoryItem(i, quest, info.SpeakerFormId is > 0 ? info.SpeakerFormId : null, key);
                arranged |= key is not null;
                notNamedKeyed |= key is not null && items[i].Speaker is null;
            }

            arranged &= items.Length >= 2;
            order = StoryOrder.Arrange(items, rule);
        }

        return new DialogueStoryChain(stored, [.. order.Select(i => nodes[i])], order, rule, arranged,
            notNamedKeyed);
    }
}
