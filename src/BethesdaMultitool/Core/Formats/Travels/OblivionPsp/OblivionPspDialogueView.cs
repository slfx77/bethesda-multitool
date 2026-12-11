using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>Projects the pack's conversation states and stored targets into the existing Dialogue workspace.</summary>
internal sealed class OblivionPspDialogueView : IClassicDialogueView
{
    private readonly ClassicDialogueIds _ids = new();
    private readonly List<TopicDialogueNode> _replies = [];

    public DialogueTreeResult Tree { get; } = new();
    public FormIdResolver Names { get; } = new([], []);
    public string? SpeakerDetail(uint speakerFormId) => null;

    public void AddTo(Dictionary<uint, TopicDialogueNode> index)
    {
        foreach (var reply in _replies)
        {
            index.TryAdd(reply.TopicFormId, reply);
            foreach (var row in reply.InfoChain)
            {
                index.TryAdd(row.Info.FormId, reply);
            }
        }
    }

    internal static OblivionPspDialogueView Read(string path, IStringCatalog strings, CancellationToken token)
    {
        using var pack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, path);
        if (pack is null)
        {
            return new OblivionPspDialogueView();
        }

        var scan = OblivionPspBlockResourceScan.Scan(pack, [OblivionPspBlockResourceScan.ConversationType],
            OblivionPspBlockResourceScan.MaximumEntryBytes, OblivionPspBlockResourceScan.MaximumKeptPayloadBytes,
            token);
        var conversations = OblivionPspConversationSet.Build(scan.Of(OblivionPspBlockResourceScan.ConversationType), token);
        if (conversations.Entries.Count == 0)
        {
            return new OblivionPspDialogueView();
        }

        var texts = new OblivionPspTextLookup(OblivionPspStringDatabases.Load(pack, token).Read);
        var build = OblivionPspPersistentStreamTable.Retail.Match(pack.Archive)?.Build;
        return Build(conversations, texts, build, strings, token);
    }

    internal static OblivionPspDialogueView Build(OblivionPspConversationSet conversations, OblivionPspTextLookup texts,
        string? build, IStringCatalog strings, CancellationToken token)
    {
        var view = new OblivionPspDialogueView();
        foreach (var entry in conversations.Entries)
        {
            token.ThrowIfCancellationRequested();
            view.AddConversation(entry, texts, build, strings);
        }

        return view;
    }

    private void AddConversation(OblivionPspConversationEntry entry, OblivionPspTextLookup texts,
        string? build, IStringCatalog strings)
    {
        var conversation = entry.Conversation;
        if (conversation.States.Count == 0)
        {
            return;
        }

        var groupId = _ids.Next();
        var name = entry.Name.Length == 0 ? entry.FirstPlace.MemberName : entry.Name;
        if (entry.VariantCount > 1)
        {
            name = strings.Format("Dialogue_Psp_Variant", name, entry.Variant.ToString(strings.Culture));
        }

        var group = new QuestDialogueNode { QuestFormId = groupId, QuestName = name };
        Tree.QuestTrees.Add(groupId, group);
        Names.EditorIds[groupId] = entry.Name;
        Names.DisplayNames[groupId] = name;
        var reading = OblivionPspTalkReading.ForConversations(build, entry.Resource.Family);
        var start = conversation.FirstStateIndexWithNumber(conversation.StoredStart);
        var states = conversation.States.Select((state, index) => Topic(groupId,
            strings.Format("Dialogue_Psp_StateSlot", state.Number.ToString(strings.Culture),
                (index + 1).ToString(strings.Culture)), null, new OblivionPspDialogueTopic
            {
                Strings = strings,
                Member = entry.FirstPlace.MemberName,
                Order = index == start ? 1 : index + 2,
                Next = state.Next,
                HintKey = index == start ? reading.Reads(OblivionPspTalkRule.Rule2)
                    ? "Dialogue_Psp_OpeningState" : "Dialogue_Psp_StoredOpeningState" : null
            })).ToArray();
        group.Topics.AddRange(states);
        var links = new List<(TopicDialogueNode Reply, int Target)>();
        var storedOnly = !reading.Matches;
        for (var index = 0; index < states.Length; index++)
        {
            var topic = states[index];
            var state = conversation.States[index];
            var chain = topic.InfoChain;
            var transferred = false;
            foreach (var line in state.Lines)
            {
                var hasTarget = line.Target is byte target && target != OblivionPspConversation.NoState;
                var destination = hasTarget ? entry.Resource.StateUsedByLine(conversation, line) : -1;
                var row = AddRow(topic, line.IdName, Lookup(texts, line.Key, line.IdName, strings), line.Actions,
                    line.Target, null, hasTarget && destination < 0 ? "Dialogue_Psp_UnresolvedTarget" : null);
                if (!hasTarget)
                {
                    continue;
                }

                if (destination >= 0)
                {
                    row.ChoiceTopics.Add(states[destination]);
                }

                transferred = true;
                break;
            }

            if (transferred)
            {
                continue;
            }

            var options = state.Groups.SelectMany(static group => group.Choices)
                .Where(choice => reading.Program != OblivionPspTalkProgram.April27 || !reading.Matches || choice.Status != 0)
                .ToArray();
            if (options.Length == 0)
            {
                if (chain.Count == 0)
                {
                    AddRow(topic, null, null, [], null, "Dialogue_Psp_NoLines");
                }

                continue;
            }

            var offer = chain.Count > 0 ? chain[^1] : AddRow(topic, null, null, [], null, "Dialogue_Psp_Choose");
            foreach (var choice in options)
            {
                var destination = entry.Resource.StateUsedByChoice(conversation, choice);
                var hint = storedOnly ? "Dialogue_Psp_StoredBranch" : null;
                var reply = Topic(groupId, Lookup(texts, choice.Key, choice.IdName, strings), choice.IdName,
                    new OblivionPspDialogueTopic
                    {
                        Strings = strings,
                        Member = entry.FirstPlace.MemberName,
                        Choice = choice,
                        HintKey = hint,
                        EmptyStepKey = choice.Target switch
                        {
                            OblivionPspConversation.NoState when !storedOnly => "Dialogue_Psp_Ends",
                            OblivionPspConversation.NoState => "Dialogue_Psp_NoStoredTarget",
                            _ => "Dialogue_Psp_UnresolvedTarget"
                        }
                    });
                offer.ChoiceTopics.Add(reply);
                _replies.Add(reply);
                if (destination >= 0)
                {
                    links.Add((reply, destination));
                }
            }
        }

        foreach (var (reply, target) in links)
        {
            foreach (var row in states[target].InfoChain)
            {
                reply.InfoChain.Add(row with
                {
                    Info = row.Info with { FormId = _ids.Next(), TopicFormId = reply.TopicFormId }
                });
            }
        }
    }

    private TopicDialogueNode Topic(uint group, string title, string? editorId, OblivionPspDialogueTopic detail)
    {
        var id = _ids.Next();
        return new TopicDialogueNode
        {
            TopicFormId = id,
            TopicName = title,
            Topic = new DialogTopicRecord
            {
                FormId = id, QuestFormId = group, FullName = title, EditorId = editorId, Classic = detail
            }
        };
    }

    private InfoDialogueNode AddRow(TopicDialogueNode topic, string? editorId, string? text,
        IReadOnlyList<OblivionPspConversationAction> actions, byte? target, string? noteKey, string? endKey = null)
    {
        var row = new InfoDialogueNode
        {
            Info = new DialogueRecord
            {
                FormId = _ids.Next(), QuestFormId = topic.Topic!.QuestFormId, TopicFormId = topic.TopicFormId,
                EditorId = editorId,
                Responses = text is null ? [] : [new DialogueResponse { Text = text, ResponseNumber = 1 }],
                Classic = new OblivionPspDialogueLine
                {
                    Topic = (OblivionPspDialogueTopic)topic.Topic.Classic!,
                    Ordinal = topic.InfoChain.Count + 1,
                    TextId = editorId,
                    Actions = actions,
                    Target = target,
                    NoteKey = noteKey,
                    EndKey = endKey
                }
            }
        };
        topic.InfoChain.Add(row);
        return row;
    }

    private static string Lookup(OblivionPspTextLookup texts, uint key, string name, IStringCatalog strings)
    {
        var text = texts.Find(key).Text;
        return !string.IsNullOrWhiteSpace(text) ? text : strings.Format("Dialogue_Psp_MissingText", name);
    }
}
