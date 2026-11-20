using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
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
        StoryOrderRule? rule, bool arranged, bool notNamedKeyed, TestOrderKind testOrder)
    {
        Source = source;
        Nodes = nodes;
        StoredPositions = storedPositions;
        Rule = rule;
        Arranged = arranged;
        NotNamedKeyed = notNamedKeyed;
        TestOrder = testOrder;
    }

    /// <summary>The responses in the source's order, which this chain was arranged from.</summary>
    internal DialogueStoredChain Source { get; }

    /// <summary>The responses in story order (the rows, in the list's order).</summary>
    internal IReadOnlyList<InfoDialogueNode> Nodes { get; }

    /// <summary>For each row, its place in the source's order (0 for the first).</summary>
    internal IReadOnlyList<int> StoredPositions { get; }

    /// <summary>
    ///     The game's story order, or null where the responses keep the source's order (every game but Oblivion,
    ///     Morrowind, the original Skyrim and Fallout 3, a memory dump, a big-endian master and Skyrim Special
    ///     Edition).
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
    ///     Which order the rows' Details line names where the order was arranged (DIALOGUE-STORY-ORDER B.2): Read where
    ///     the rule reads its order and the load qualifies (Morrowind with every master of the opened file loaded:
    ///     Morrowind rules 1, 3 and 4; Skyrim with Skyrim.esm alone), else File; None without a rule.
    /// </summary>
    internal TestOrderKind TestOrder { get; }

    /// <summary>
    ///     The story order of <paramref name="stored" />: each response's key on its own quest's stages (<see
    ///     cref="StageKey" />, the INFO's quest, the scale from <paramref name="scales" />), its speaker as the row
    ///     shows it (the INFO's speaker FormID; none: not named), then <see cref="StoryOrder.Arrange" /> with the
    ///     game's rule (<see cref="StoryOrderRules.For" />). A game without a rule, a memory dump and a big-endian
    ///     (Xbox 360) master, whose stages are not read (QuestStageScales.BigEndianQuests), keep the source's order.
    ///     Morrowind (STORY-MW): an INFO has no quest, so a slice is one speaker's lines (the actor the ONAM names,
    ///     else the stored ONAM id the row shows, case ignored, else not named), and each line's key is read on the
    ///     journal its slice tests most (<see cref="Tes3JournalKey" />) with that journal's merged entries
    ///     (<see cref="QuestStageScales.ForJournal" />).
    /// </summary>
    /// <param name="stored">The step's responses in the source's order.</param>
    /// <param name="scales">The quests' stages (and Morrowind's journals).</param>
    /// <param name="game">The records' game.</param>
    /// <param name="memoryDump">A memory dump keeps the order it held.</param>
    /// <param name="orderIsRead">
    ///     Whether this load's order is the order the game tests the responses in (StoryOrderRules.OrderIsRead): a
    ///     rule that reads its order then names Read.
    /// </param>
    internal static DialogueStoryChain Arrange(DialogueStoredChain stored, QuestStageScales scales, BethesdaGame game,
        bool memoryDump = false, bool orderIsRead = false)
    {
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentNullException.ThrowIfNull(scales);
        var nodes = stored.Nodes;
        // A memory dump keeps the order it held; a big-endian (Xbox 360) master's stages are not read (A2); story
        // order was measured on the original Skyrim only (D.3).
        var rule = memoryDump || scales.BigEndianQuests || scales.SkyrimSpecialEdition
            ? null
            : StoryOrderRules.For(game);
        int[] order;
        var arranged = false;
        var notNamedKeyed = false;
        if (rule is null)
        {
            order = [.. Enumerable.Range(0, nodes.Count)];
        }
        else
        {
            var items = game == BethesdaGame.Morrowind
                ? Tes3Items(nodes, scales)
                : Items(nodes, stored.Topic, scales, game);
            foreach (var item in items)
            {
                arranged |= item.Key is not null;
                notNamedKeyed |= item.Key is not null && item.Speaker is null;
            }

            arranged &= items.Length >= 2;
            order = StoryOrder.Arrange(items, rule);
        }

        return new DialogueStoryChain(stored, [.. order.Select(i => nodes[i])], order, rule, arranged,
            notNamedKeyed, TestOrderOf(rule, orderIsRead));
    }

    /// <summary>The order the Details line names: none without a rule, Read where it is read, else File.</summary>
    private static TestOrderKind TestOrderOf(StoryOrderRule? rule, bool orderIsRead)
    {
        if (rule is null)
        {
            return TestOrderKind.None;
        }

        return rule.ReadsOrder && orderIsRead ? TestOrderKind.Read : TestOrderKind.File;
    }

    /// <summary>
    ///     Each response's quest, speaker and key on its own quest's stages (STORY-OB): the INFO's quest, else the one
    ///     it takes from its topic (DialogueQuestOwnership.TopicQuestFor: Skyrim's QNAM, the rule the Dialogue tab's
    ///     quest view and the record details use).
    /// </summary>
    private static StoryItem[] Items(IReadOnlyList<InfoDialogueNode> nodes, TopicDialogueNode? topic,
        QuestStageScales scales, BethesdaGame game)
    {
        var items = new StoryItem[nodes.Count];
        for (var i = 0; i < items.Length; i++)
        {
            var info = nodes[i].Info;
            var quest = info.QuestFormId is > 0
                ? info.QuestFormId
                : DialogueQuestOwnership.TopicQuestFor(info, topic, game);
            var key = StageKey.For(info, quest, scales.For(quest), game).Value;
            items[i] = new StoryItem(i, quest, info.SpeakerFormId is > 0 ? info.SpeakerFormId : null, key);
        }

        return items;
    }

    /// <summary>
    ///     Morrowind's items: no quest; the speaker the row shows (an ONAM id that names no actor is given a key of its
    ///     own, counted down from uint.MaxValue, so the lines of one stored id form one slice); each line's key on the
    ///     journal its slice tests most.
    /// </summary>
    private static StoryItem[] Tes3Items(IReadOnlyList<InfoDialogueNode> nodes, QuestStageScales scales)
    {
        var unresolved = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        var speakers = new uint?[nodes.Count];
        var slices = new Dictionary<uint, List<DialogueRecord>>();
        for (var i = 0; i < nodes.Count; i++)
        {
            var info = nodes[i].Info;
            uint? speaker = null;
            if (info.SpeakerFormId is > 0)
            {
                speaker = info.SpeakerFormId;
            }
            else if (info.Tes3?.Speaker is { Length: > 0 } storedId)
            {
                if (!unresolved.TryGetValue(storedId, out var own))
                {
                    own = uint.MaxValue - (uint)unresolved.Count;
                    unresolved.Add(storedId, own);
                }

                speaker = own;
            }

            speakers[i] = speaker;
            var slice = speaker ?? 0;
            if (!slices.TryGetValue(slice, out var lines))
            {
                lines = [];
                slices.Add(slice, lines);
            }

            lines.Add(info);
        }

        var journals = new Dictionary<uint, string?>();
        foreach (var (slice, lines) in slices)
        {
            journals.Add(slice, Tes3JournalKey.MostTested(lines));
        }

        var items = new StoryItem[nodes.Count];
        for (var i = 0; i < items.Length; i++)
        {
            var journal = journals[speakers[i] ?? 0];
            var key = Tes3JournalKey.For(nodes[i].Info, journal, scales.ForJournal(journal)).Value;
            items[i] = new StoryItem(i, null, speakers[i], key);
        }

        return items;
    }
}
