using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     The merged Morrowind dialogue of one record collection (<see cref="Tes3DialogueTreeBuilder" />): topics by
///     name, their INFOs in PNAM order, the Choice steps, and the lookups the views, the Dialogue tab and the CLI use.
///     Names compare with <see cref="StringComparer.OrdinalIgnoreCase" />.
/// </summary>
internal sealed class Tes3DialogueView
{
    private readonly Dictionary<string, TopicDialogueNode> _topicsByName;
    private readonly Dictionary<uint, TopicDialogueNode> _topicsByFormId;
    private readonly Dictionary<uint, InfoDialogueNode> _infos;
    private readonly Dictionary<uint, TopicDialogueNode> _topicOfInfo;
    private readonly Dictionary<string, Dictionary<int, InfoDialogueNode>> _journalEntries;
    private readonly Dictionary<uint, int> _definitions;

    internal Tes3DialogueView(
        List<TopicDialogueNode> topics,
        List<TopicDialogueNode> choiceSteps,
        Dictionary<uint, TopicDialogueNode> topicAliases,
        Dictionary<uint, InfoDialogueNode> infos,
        Dictionary<uint, TopicDialogueNode> topicOfInfo,
        Dictionary<string, Dictionary<int, InfoDialogueNode>> journalEntries,
        Dictionary<uint, int> definitions,
        int unplacedInfoCount,
        int infosWithoutTopic)
    {
        Topics = topics;
        ChoiceSteps = choiceSteps;
        TopicAliases = topicAliases;
        _infos = infos;
        _topicOfInfo = topicOfInfo;
        _journalEntries = journalEntries;
        _definitions = definitions;
        UnplacedInfoCount = unplacedInfoCount;
        InfosWithoutTopic = infosWithoutTopic;
        Tree = new DialogueTreeResult { OrphanTopics = topics };

        _topicsByName = new Dictionary<string, TopicDialogueNode>(StringComparer.OrdinalIgnoreCase);
        _topicsByFormId = [];
        foreach (var topic in topics)
        {
            if (topic.TopicName is { } name)
            {
                _topicsByName.TryAdd(name, topic);
            }

            _topicsByFormId.TryAdd(topic.TopicFormId, topic);
        }

        foreach (var step in choiceSteps)
        {
            _topicsByFormId.TryAdd(step.TopicFormId, step);
        }

        foreach (var (alias, topic) in topicAliases)
        {
            _topicsByFormId.TryAdd(alias, topic);
        }
    }

    /// <summary>
    ///     The tree the Dialogue tab shows: every merged topic as an orphan topic (Morrowind has no quests).
    /// </summary>
    internal DialogueTreeResult Tree { get; }

    /// <summary>The merged topics in first-seen order (read only; the tree holds the same list).</summary>
    internal List<TopicDialogueNode> Topics { get; }

    /// <summary>The synthetic Choice step topics in creation order (read only).</summary>
    internal List<TopicDialogueNode> ChoiceSteps { get; }

    /// <summary>
    ///     Every DIAL FormID of a name that is not its winner, mapped to the name's merged topic (read only).
    /// </summary>
    internal Dictionary<uint, TopicDialogueNode> TopicAliases { get; }

    /// <summary>
    ///     A later file's new INFOs whose PNAM named no INFO of the chain (appended at its end; a deleted one
    ///     included). No reader at present.
    /// </summary>
    internal int UnplacedInfoCount { get; }

    /// <summary>INFOs whose topic FormID named no DIAL.</summary>
    internal int InfosWithoutTopic { get; }

    /// <summary>The merged topic of a name.</summary>
    internal TopicDialogueNode? FindTopic(string? name)
    {
        return string.IsNullOrEmpty(name) ? null : _topicsByName.GetValueOrDefault(name);
    }

    /// <summary>
    ///     The merged topic of a FormID: a name's winner, one of its other DIAL FormIDs, or a Choice step.
    /// </summary>
    internal TopicDialogueNode? FindTopic(uint formId)
    {
        return _topicsByFormId.GetValueOrDefault(formId);
    }

    /// <summary>The node of an INFO in its merged chain; null for an INFO the merge replaced or deleted.</summary>
    internal InfoDialogueNode? FindInfo(uint infoFormId)
    {
        return _infos.GetValueOrDefault(infoFormId);
    }

    /// <summary>The merged topic whose chain holds the INFO.</summary>
    internal TopicDialogueNode? FindTopicOfInfo(uint infoFormId)
    {
        return _topicOfInfo.GetValueOrDefault(infoFormId);
    }

    /// <summary>The first INFO of a journal topic whose index is <paramref name="index" />.</summary>
    internal InfoDialogueNode? FindJournalEntry(string journalId, int index)
    {
        return _journalEntries.TryGetValue(journalId, out var entries) ? entries.GetValueOrDefault(index) : null;
    }

    /// <summary>The number of DIAL records of the topic's name across the collection.</summary>
    internal int DefinitionCount(TopicDialogueNode topic)
    {
        return _definitions.GetValueOrDefault(topic.TopicFormId);
    }
}
