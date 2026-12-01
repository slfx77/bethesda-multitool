using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>One topic as a quest lists it: the topic and the lines the viewer shows under that quest.</summary>
internal sealed record DialogueQuestTopic(TopicDialogueNode Topic, IReadOnlyList<InfoDialogueNode> Lines);

/// <summary>A Quest picker node: the quest, the tree's name for it (null without a tree node), its topics.</summary>
internal sealed record DialogueQuestTopicGroup(
    uint QuestFormId,
    string? QuestName,
    IReadOnlyList<DialogueQuestTopic> Topics);

/// <summary>What the Quest picker reaches, for `dialogue stats` and the retail check.</summary>
internal sealed record DialogueQuestPickerCoverage(
    int QuestsListed,
    int QuestsWithoutTreeNode,
    IReadOnlyList<uint> QuestsWithoutTreeNodeSample,
    int SharedTopics,
    int Lines,
    int LinesUnderQuests,
    int LinesUnassignedOnly,
    int LinesInNoNode);

/// <summary>
///     The Quest picker's grouping: every quest that owns a line of a topic (DialogueQuestOwnership.EffectiveQuest)
///     lists that topic with only its own lines, besides the tree's single placement, so a shared topic appears under
///     each of its quests and each line under exactly one quest. The dialogue tree itself is not changed.
/// </summary>
internal sealed class DialogueQuestTopicIndex
{
    private readonly Dictionary<uint, DialogueQuestTopicGroup> _byQuest;

    private DialogueQuestTopicIndex(List<DialogueQuestTopicGroup> groups)
    {
        Groups = groups;
        _byQuest = groups.ToDictionary(group => group.QuestFormId);
        TopicsByQuest = groups.ToDictionary(group => group.QuestFormId,
            group => (IReadOnlyList<TopicDialogueNode>)group.Topics.Select(topic => topic.Topic).ToList());
    }

    /// <summary>The groups in build order: the tree's quests, then quests reached through their lines.</summary>
    internal IReadOnlyList<DialogueQuestTopicGroup> Groups { get; }

    /// <summary>Each quest's topics, for the viewer's loopback and parent search under a quest filter.</summary>
    internal IReadOnlyDictionary<uint, IReadOnlyList<TopicDialogueNode>> TopicsByQuest { get; }

    internal DialogueQuestTopicGroup? Find(uint questFormId) => _byQuest.GetValueOrDefault(questFormId);

    /// <summary>
    ///     Builds the index: every quest the tree lists keeps its topics, and every quest a line's effective quest
    ///     names lists that line's topic. The lines of (quest Q, topic T) are exactly what
    ///     <c>DialogueViewerHelper.FilterInfoChain(T, Q, null, game, strictQuestFilter: true)</c> returns: the same
    ///     predicate over the same chain in the same order.
    /// </summary>
    internal static DialogueQuestTopicIndex Build(DialogueTreeResult tree, BethesdaGame game)
    {
        var order = new Dictionary<uint, (List<TopicDialogueNode> Order, HashSet<TopicDialogueNode> Seen)>();

        void Add(uint quest, TopicDialogueNode topic)
        {
            if (quest == 0)
            {
                return;
            }

            if (!order.TryGetValue(quest, out var entry))
            {
                entry = (new List<TopicDialogueNode>(),
                    new HashSet<TopicDialogueNode>(ReferenceEqualityComparer.Instance));
                order[quest] = entry;
            }

            // By reference: TopicDialogueNode is a record, and value equality must not merge two nodes.
            if (entry.Seen.Add(topic))
            {
                entry.Order.Add(topic);
            }
        }

        foreach (var (questId, node) in tree.QuestTrees)
        {
            foreach (var topic in node.Topics)
            {
                Add(questId, topic);
            }
        }

        var lines = new Dictionary<TopicDialogueNode, Dictionary<uint, List<InfoDialogueNode>>>(
            ReferenceEqualityComparer.Instance);
        foreach (var topic in TreeTopics(tree))
        {
            var parent = DialogueQuestOwnership.InheritanceParent(topic, game);
            foreach (var info in topic.InfoChain)
            {
                if (DialogueQuestOwnership.EffectiveQuest(info, parent) is not { } quest || quest == 0)
                {
                    continue;
                }

                Add(quest, topic);
                if (!lines.TryGetValue(topic, out var byQuest))
                {
                    byQuest = new Dictionary<uint, List<InfoDialogueNode>>();
                    lines[topic] = byQuest;
                }

                if (!byQuest.TryGetValue(quest, out var list))
                {
                    list = [];
                    byQuest[quest] = list;
                }

                list.Add(info);
            }
        }

        var groups = new List<DialogueQuestTopicGroup>(order.Count);
        foreach (var (questId, entry) in order)
        {
            var topics = entry.Order
                .Select(topic => new DialogueQuestTopic(topic,
                    lines.TryGetValue(topic, out var byQuest) && byQuest.TryGetValue(questId, out var list)
                        ? list
                        : new List<InfoDialogueNode>()))
                .ToList();
            var questName = tree.QuestTrees.TryGetValue(questId, out var questNode) ? questNode.QuestName : null;
            groups.Add(new DialogueQuestTopicGroup(questId, questName, topics));
        }

        return new DialogueQuestTopicIndex(groups);
    }

    /// <summary>Counts what the picker reaches; each INFO of the tree is counted once.</summary>
    internal DialogueQuestPickerCoverage MeasureCoverage(DialogueTreeResult tree)
    {
        var all = new HashSet<InfoDialogueNode>(ReferenceEqualityComparer.Instance);
        foreach (var topic in TreeTopics(tree))
        {
            foreach (var info in topic.InfoChain)
            {
                all.Add(info);
            }
        }

        var under = new HashSet<InfoDialogueNode>(ReferenceEqualityComparer.Instance);
        var perTopic = new Dictionary<TopicDialogueNode, int>(ReferenceEqualityComparer.Instance);
        foreach (var group in Groups)
        {
            foreach (var listed in group.Topics)
            {
                perTopic[listed.Topic] = perTopic.GetValueOrDefault(listed.Topic) + 1;
                foreach (var info in listed.Lines)
                {
                    under.Add(info);
                }
            }
        }

        var unassigned = new HashSet<InfoDialogueNode>(ReferenceEqualityComparer.Instance);
        foreach (var topic in tree.OrphanTopics)
        {
            foreach (var info in topic.InfoChain)
            {
                if (!under.Contains(info))
                {
                    unassigned.Add(info);
                }
            }
        }

        var withoutNode = Groups
            .Select(group => group.QuestFormId)
            .Where(questId => !tree.QuestTrees.ContainsKey(questId))
            .Order()
            .ToList();
        return new DialogueQuestPickerCoverage(
            Groups.Count,
            withoutNode.Count,
            withoutNode.Take(5).ToList(),
            perTopic.Values.Count(count => count >= 2),
            all.Count,
            under.Count,
            unassigned.Count,
            all.Count - under.Count - unassigned.Count);
    }

    /// <summary>The topics whose name or shown lines match the search; all of them for a blank query.</summary>
    internal static List<DialogueQuestTopic> FilterTopics(IReadOnlyList<DialogueQuestTopic> topics, string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [.. topics];
        }

        return topics.Where(topic => Matches(topic, query)).ToList();
    }

    /// <summary>
    ///     Whether the topic's name, EditorID or full name, or one of the lines this quest shows (prompt or response
    ///     text), contains the query, ignoring case.
    /// </summary>
    internal static bool Matches(DialogueQuestTopic topic, string query)
    {
        bool Has(string? text) => text?.Contains(query, StringComparison.OrdinalIgnoreCase) == true;

        if (Has(topic.Topic.TopicName) || Has(topic.Topic.Topic?.EditorId) || Has(topic.Topic.Topic?.FullName))
        {
            return true;
        }

        return topic.Lines.Any(line => Has(line.Info.PromptText) ||
                                       line.Info.Responses.Any(response => Has(response.Text)));
    }

    /// <summary>
    ///     The order the Quest picker lists topics in: Priority descending, then a classic view topic's place among its
    ///     quest node's topics (ClassicDialogueTopic.Order: a Fallout script's Start steps, then its nodes in procedure
    ///     order; a Battlespire talker's starts, then its steps in walk order; 0 for every other game), then the topic
    ///     name ignoring case. The picker's rows and <see cref="SelectQuest" /> both sort through this one comparison.
    /// </summary>
    internal static IEnumerable<T> InPickerOrder<T>(IEnumerable<T> rows, Func<T, TopicDialogueNode> topicOf) =>
        rows.OrderByDescending(row => topicOf(row).Topic?.Priority ?? 0f)
            .ThenBy(row => topicOf(row).Topic?.Classic?.Order ?? 0)
            .ThenBy(row => topicOf(row).TopicName ?? "", StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     One quest as the Quest picker lists it, as a tree of one quest node whose topics, in the picker's order,
    ///     are copies holding only that quest's lines. Each copied line is a copy whose links to a topic of the
    ///     quest's group point at that topic's copy, so a linked topic prints this quest's lines; a link to a topic
    ///     outside the group keeps the original node, as before. No node of the source tree is changed. Null when no
    ///     quest node and no line names the quest.
    /// </summary>
    internal static DialogueTreeResult? SelectQuest(DialogueTreeResult tree, uint questFormId, BethesdaGame game,
        Func<uint, string?>? questName = null)
    {
        if (Build(tree, game).Find(questFormId) is not { } group)
        {
            return null;
        }

        var ordered = InPickerOrder(group.Topics, topic => topic.Topic).ToList();
        var copies = new Dictionary<TopicDialogueNode, TopicDialogueNode>(ReferenceEqualityComparer.Instance);
        foreach (var topic in ordered)
        {
            copies[topic.Topic] = topic.Topic with { InfoChain = new List<InfoDialogueNode>() };
        }

        foreach (var topic in ordered)
        {
            var chain = copies[topic.Topic].InfoChain;
            foreach (var line in topic.Lines)
            {
                chain.Add(line with
                {
                    ChoiceTopics = line.ChoiceTopics
                        .Select(linked => copies.GetValueOrDefault(linked) ?? linked)
                        .ToList()
                });
            }
        }

        return new DialogueTreeResult
        {
            QuestTrees = new Dictionary<uint, QuestDialogueNode>
            {
                [questFormId] = new QuestDialogueNode
                {
                    QuestFormId = questFormId,
                    QuestName = group.QuestName ?? questName?.Invoke(questFormId),
                    Topics = ordered.Select(topic => copies[topic.Topic]).ToList()
                }
            },
            OrphanTopics = []
        };
    }

    /// <summary>Every topic of the tree once, by reference: the quest nodes' topics, then the orphan topics.</summary>
    private static IEnumerable<TopicDialogueNode> TreeTopics(DialogueTreeResult tree)
    {
        var seen = new HashSet<TopicDialogueNode>(ReferenceEqualityComparer.Instance);
        foreach (var topic in tree.QuestTrees.Values.SelectMany(node => node.Topics).Concat(tree.OrphanTopics))
        {
            if (seen.Add(topic))
            {
                yield return topic;
            }
        }
    }
}
