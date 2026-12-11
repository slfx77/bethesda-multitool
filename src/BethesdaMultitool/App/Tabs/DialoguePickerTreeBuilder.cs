using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

/// <summary>
///     Builds the dialogue picker TreeView node hierarchy from dialogue tree data.
///     Handles both Quest-grouped and NPC-grouped modes with search filtering.
/// </summary>
internal static class DialoguePickerTreeBuilder
{
    /// <summary>
    ///     Builds quest-grouped root nodes for the dialogue picker tree: every quest of
    ///     <paramref name="questTopics" />, each topic with only that quest's lines (a shared topic sits under each
    ///     quest that owns one of its lines), sorted by the name each node shows.
    /// </summary>
    public static List<TreeViewNode> BuildQuestPickerNodes(
        DialogueTreeResult tree, DialogueQuestTopicIndex questTopics, string? searchQuery,
        Func<uint, string>? resolveFormName = null)
    {
        var nodes = new List<TreeViewNode>();

        var quests = questTopics.Groups
            .Select(group => (Group: group,
                Name: resolveFormName?.Invoke(group.QuestFormId) ?? group.QuestName ?? $"0x{group.QuestFormId:X8}"))
            .OrderBy(quest => quest.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var (group, questName) in quests)
        {
            // A quest found by its own name keeps every topic (DialoguePickerSearch).
            var matchingTopics = DialoguePickerSearch.QuestTopics(group.Topics, searchQuery, questName,
                group.QuestName);
            if (matchingTopics.Count == 0)
            {
                continue;
            }

            var questNode = new EsmBrowserNode
            {
                DisplayName = questName,
                Count = matchingTopics.Count,
                CountText = RecordUseWords.CountText(matchingTopics.Count, Strings.Display),
                CountWords = RecordUseWords.CountWords(matchingTopics.Count, TreeCountNoun.Topics, Strings.Display),
                NodeType = "Category",
                HasUnrealizedChildren = true,
                DataObject = new QuestPickerData(group.QuestFormId, matchingTopics)
            };

            nodes.Add(new TreeViewNode { Content = questNode, HasUnrealizedChildren = true });
        }

        var orphanTopics = DialogueMetadataBuilder.FilterTopics(tree.OrphanTopics, searchQuery);
        if (orphanTopics.Count > 0)
        {
            var orphanNode = new EsmBrowserNode
            {
                DisplayName = Strings.Get("Dialogue_UnassignedTopics"),
                Count = orphanTopics.Count,
                CountText = RecordUseWords.CountText(orphanTopics.Count, Strings.Display),
                CountWords = RecordUseWords.CountWords(orphanTopics.Count, TreeCountNoun.Topics, Strings.Display),
                NodeType = "Category",
                HasUnrealizedChildren = true,
                DataObject = orphanTopics
            };

            nodes.Add(new TreeViewNode { Content = orphanNode, HasUnrealizedChildren = true });
        }

        return nodes;
    }

    /// <summary>
    ///     Builds NPC-grouped root nodes for the dialogue picker tree; <paramref name="detail" /> gives a speaker row's
    ///     second text (a Fallout script's SCRIPTS.LST comment, which tells apart speakers that share a label; a
    ///     Battlespire talker's prefix and the player's sex), or null.
    /// </summary>
    public static List<TreeViewNode> BuildNpcPickerNodes(
        Dictionary<uint, List<TopicDialogueNode>> topicsBySpeaker,
        Func<uint, string> resolveFormName,
        string? searchQuery,
        Func<uint, string?>? detail = null)
    {
        var nodes = new List<TreeViewNode>();

        var speakers = topicsBySpeaker
            .Select(kv =>
            {
                // A speaker found by their own name or second text keeps every topic (DialoguePickerSearch).
                var name = resolveFormName(kv.Key);
                return (FormId: kv.Key, Name: name,
                    Topics: DialoguePickerSearch.SpeakerTopics(kv.Value, searchQuery, name, detail?.Invoke(kv.Key)));
            })
            .Where(s => s.Topics.Count > 0)
            .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var speaker in speakers)
        {
            var speakerNode = new EsmBrowserNode
            {
                DisplayName = speaker.Name,
                Detail = detail?.Invoke(speaker.FormId),
                Count = speaker.Topics.Count,
                CountText = RecordUseWords.CountText(speaker.Topics.Count, Strings.Display),
                CountWords = RecordUseWords.CountWords(speaker.Topics.Count, TreeCountNoun.Topics, Strings.Display),
                NodeType = "Category",
                HasUnrealizedChildren = true,
                DataObject = new SpeakerPickerData(speaker.FormId, speaker.Topics)
            };

            nodes.Add(new TreeViewNode { Content = speakerNode, HasUnrealizedChildren = true });
        }

        return nodes;
    }

    /// <summary>
    ///     Expands a category node, creating child topic nodes. Called from TreeView_Expanding.
    /// </summary>
    public static void ExpandCategoryNode(
        TreeViewExpandingEventArgs args,
        bool _pickerByQuest,
        Func<uint, string> _resolveFormName,
        bool showEditorIds = false)
    {
        if (!args.Node.HasUnrealizedChildren || args.Node.Content is not EsmBrowserNode node)
        {
            return;
        }

        // NPC mode: speaker root → category sub-nodes (Topic, Conversation, Combat, etc.); a classic view speaker's
        // steps directly, in their order (a step has no topic type, so a kind row would only say "Topic").
        if (node.DataObject is SpeakerPickerData speakerData)
        {
            if (speakerData.Topics.TrueForAll(static topic => topic.Topic?.Classic is not null))
            {
                ExpandTopicRows(args.Node, speakerData.Topics.Select(topic => (topic, topic.InfoChain.Count)),
                    speakerData.SpeakerFormId, null, showEditorIds);
            }
            else
            {
                ExpandSpeakerIntoCategoryNodes(args.Node, speakerData);
            }

            args.Node.HasUnrealizedChildren = false;
            return;
        }

        // NPC mode: category sub-node → individual topics
        if (node.DataObject is SpeakerCategoryPickerData categoryData)
        {
            ExpandTopicRows(args.Node, categoryData.Topics.Select(topic => (topic, topic.InfoChain.Count)),
                categoryData.SpeakerFormId, null, showEditorIds);
            args.Node.HasUnrealizedChildren = false;
            return;
        }

        if (node.DataObject is QuestPickerData questData)
        {
            // Each topic counts only the lines this quest shows, so a shared topic's line is counted once.
            ExpandTopicRows(args.Node, questData.Topics.Select(topic => (topic.Topic, topic.Lines.Count)),
                null, questData.QuestFormId, showEditorIds);
        }
        else if (node.DataObject is List<TopicDialogueNode> orphanTopics)
        {
            ExpandTopicRows(args.Node, orphanTopics.Select(topic => (topic, topic.InfoChain.Count)),
                null, null, showEditorIds);
        }
        else
        {
            return;
        }

        args.Node.HasUnrealizedChildren = false;
    }

    /// <summary>
    ///     Expands a speaker root node into category sub-nodes grouped by TopicType,
    ///     matching the GECK's dialogue tree organization (Topic, Conversation, Combat, etc.).
    /// </summary>
    private static void ExpandSpeakerIntoCategoryNodes(TreeViewNode parentNode, SpeakerPickerData speakerData)
    {
        var topicsByType = new Dictionary<byte, List<TopicDialogueNode>>();
        foreach (var topic in speakerData.Topics)
        {
            var topicType = topic.Topic?.TopicType ?? 0;
            if (!topicsByType.TryGetValue(topicType, out var list))
            {
                list = [];
                topicsByType[topicType] = list;
            }

            list.Add(topic);
        }

        foreach (var (typeCode, topics) in topicsByType.OrderBy(pair => pair.Key))
        {
            var typeName = topics[0].Topic?.TopicTypeName ?? DialogTopicRecord.GetTopicTypeName(typeCode);
            var categoryNode = new EsmBrowserNode
            {
                DisplayName = typeName,
                Count = topics.Count,
                CountText = RecordUseWords.CountText(topics.Count, Strings.Display),
                CountWords = RecordUseWords.CountWords(topics.Count, TreeCountNoun.Topics, Strings.Display),
                NodeType = "Category",
                HasUnrealizedChildren = true,
                DataObject = new SpeakerCategoryPickerData(speakerData.SpeakerFormId, typeCode, topics)
            };

            parentNode.Children.Add(new TreeViewNode { Content = categoryNode, HasUnrealizedChildren = true });
        }
    }

    /// <summary>
    ///     Expands a node by adding individual topic children, each with the number of lines it shows there.
    /// </summary>
    private static void ExpandTopicRows(
        TreeViewNode parentNode,
        IEnumerable<(TopicDialogueNode Topic, int LineCount)> rows,
        uint? speakerFormId,
        uint? questFormId,
        bool showEditorIds = false)
    {
        foreach (var (topic, lineCount) in DialogueQuestTopicIndex.InPickerOrder(rows, row => row.Topic))
        {
            var displayName = showEditorIds
                ? DialogueViewerHelper.ResolveEditorIdDisplay(topic)
                : ResolveTopicDisplayName(topic);
            var topicDataObject = WrapTopicData(topic, speakerFormId, questFormId);

            // The topic's kind in words beside its name (PickerTopicKind: none under a speaker's kind row, only said
            // for the plain "Topic"); no icon on any picker row (R2-4). The number of responses in the count column.
            var kind = PickerTopicKind.For(topic.Topic, speakerFormId is not null);
            var topicNode = new EsmBrowserNode
            {
                DisplayName = displayName,
                Detail = kind.Detail,
                SpokenDetail = kind.Spoken,
                Count = lineCount,
                CountText = RecordUseWords.CountText(lineCount, Strings.Display),
                CountWords = RecordUseWords.CountWords(lineCount, TreeCountNoun.Responses, Strings.Display),
                NodeType = "Record",
                DataObject = topicDataObject
            };

            parentNode.Children.Add(new TreeViewNode { Content = topicNode });
        }
    }

    /// <summary>
    ///     Extracts the topic from a picker data wrapper, returning null for non-topic nodes.
    /// </summary>
    public static (TopicDialogueNode? Topic, uint? SpeakerFilter, uint? QuestFilter) ExtractTopicFromInvocation(
        EsmBrowserNode browserNode)
    {
        if (browserNode.DataObject is SpeakerTopicPickerData speakerData)
        {
            return (speakerData.Topic, speakerData.SpeakerFormId, null);
        }

        if (browserNode.DataObject is QuestTopicPickerData questData)
        {
            return (questData.Topic, null, questData.QuestFormId);
        }

        if (browserNode.DataObject is TopicDialogueNode topic)
        {
            return (topic, null, null);
        }

        return (null, null, null);
    }

    /// <summary>
    ///     Checks whether a category node's topics contain a given topic FormID.
    /// </summary>
    public static bool CategoryContainsTopic(EsmBrowserNode categoryNode, uint topicFormId)
    {
        return categoryNode.DataObject switch
        {
            QuestPickerData qd => qd.Topics.Any(t => t.Topic.TopicFormId == topicFormId),
            SpeakerPickerData sd => sd.Topics.Any(t => t.TopicFormId == topicFormId),
            SpeakerCategoryPickerData sc => sc.Topics.Any(t => t.TopicFormId == topicFormId),
            List<TopicDialogueNode> list => list.Any(t => t.TopicFormId == topicFormId),
            _ => false
        };
    }

    /// <summary>
    ///     Extracts the topic FormID from a child tree node's data wrapper.
    /// </summary>
    public static uint? GetChildTopicFormId(EsmBrowserNode topicNode)
    {
        return topicNode.DataObject switch
        {
            QuestTopicPickerData qt => qt.Topic.TopicFormId,
            SpeakerTopicPickerData st => st.Topic.TopicFormId,
            TopicDialogueNode t => t.TopicFormId,
            _ => null
        };
    }

    private static string ResolveTopicDisplayName(TopicDialogueNode topic)
    {
        // Use topic name for both quest and NPC browse modes — consistent with GECK's tree view.
        // FullName is preferred (player-visible prompt text), then TopicName, EditorId, FormID.
        var fullName = topic.Topic?.FullName ?? topic.TopicName;
        var editorId = topic.Topic?.EditorId;

        // For topics with 0 INFOs (failed reads from DMP), append EditorId to disambiguate
        // duplicates like "Goodbye." that all share the same FullName
        if (fullName != null && editorId != null && topic.InfoChain.Count == 0)
        {
            return $"{fullName} ({editorId})";
        }

        return fullName ?? editorId ?? $"0x{topic.TopicFormId:X8}";
    }

    private static object WrapTopicData(TopicDialogueNode topic, uint? speakerFormId, uint? questFormId)
    {
        if (speakerFormId.HasValue)
        {
            return new SpeakerTopicPickerData(speakerFormId.Value, topic);
        }

        if (questFormId.HasValue)
        {
            return new QuestTopicPickerData(questFormId.Value, topic);
        }

        return topic;
    }

    // Typed wrappers for TreeView DataObject to disambiguate quest vs NPC picker context
    internal sealed record QuestPickerData(uint QuestFormId, IReadOnlyList<DialogueQuestTopic> Topics);

    internal sealed record SpeakerPickerData(uint SpeakerFormId, List<TopicDialogueNode> Topics);

    internal sealed record SpeakerCategoryPickerData(
        uint SpeakerFormId,
        byte TopicType,
        List<TopicDialogueNode> Topics);

    internal sealed record QuestTopicPickerData(uint QuestFormId, TopicDialogueNode Topic);

    internal sealed record SpeakerTopicPickerData(uint SpeakerFormId, TopicDialogueNode Topic);
}
