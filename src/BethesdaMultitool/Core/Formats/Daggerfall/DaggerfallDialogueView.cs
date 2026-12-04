using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>Projects quest steps into the Dialogue tab's picker, response and history model.</summary>
internal sealed class DaggerfallDialogueView(DialogueTreeResult tree, FormIdResolver names) : IClassicDialogueView
{
    public DialogueTreeResult Tree { get; } = tree;

    public FormIdResolver Names { get; } = names;

    /// <summary>The localized explanation to use when there is no step.</summary>
    public string EmptyStatusKey { get; private set; } = "Dialogue_Daggerfall_NoOffers";

    public string? SpeakerDetail(uint speakerFormId) => null;

    // Every topic is listed under its own quest and enters the regular history index.
    public void AddTo(Dictionary<uint, TopicDialogueNode> index) => ArgumentNullException.ThrowIfNull(index);

    internal const string EntryMessageField = "DialogueEntryMessage";

    internal static bool HasRecordEntry(GenericEsmRecord record) =>
        record.RecordType == DaggerfallRecordSource.QuestRecordType && record.EditorId is { Length: > 0 } &&
        record.Fields.TryGetValue(EntryMessageField, out var message) && message is int;

    /// <summary>Resolve a Records entry in this opening's tree; quest-local message numbers recur across quests.</summary>
    internal static TopicDialogueNode? RecordEntry(DialogueTreeResult? tree, GenericEsmRecord record)
    {
        if (tree is null || !HasRecordEntry(record)) return null;
        var message = (int)record.Fields[EntryMessageField]!;
        foreach (var quest in tree.QuestTrees.Values)
        {
            if (quest.Topics.FirstOrDefault() is { Topic.Classic: DaggerfallDialogueTopic source } first &&
                source.RecordId == record.FormId && source.Step.MessageId == message &&
                string.Equals(ClassicRecordNaming.ToEditorId(source.Quest.Stem), record.EditorId, StringComparison.OrdinalIgnoreCase))
            {
                return first;
            }
        }
        return null;
    }

    /// <summary>Reads only the opened install, on the tab's worker.</summary>
    internal static DaggerfallDialogueView Read(string path, RecordCollection records, IStringCatalog strings,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(strings);
        cancellationToken.ThrowIfCancellationRequested();
        (GameProfile Profile, string Root)? install = Directory.Exists(path) &&
            ClassicGameLocator.DetectFromDirectory(path) is { } profile
            ? (profile, path)
            : ClassicGameLocator.DetectRootForFile(path);
        var root = install is { } hit && hit.Profile.Game == BethesdaGame.Daggerfall ? hit.Root : null;
        var dataRoot = root is null ? null : HostPath.TryResolveExisting(root, "ARENA2");
        var emptyKey = "Dialogue_Daggerfall_UnknownRelease";
        string? noReplyKey = null;
        List<DaggerfallQuestConversation> conversations = [];
        if (dataRoot is not null && Directory.Exists(dataRoot))
        {
            var release = DaggerfallDialogueRelease.ForDataRoot(dataRoot);
            if (release.IsDemo1995)
            {
                conversations = release.ReadConversations(dataRoot, [], cancellationToken);
                emptyKey = "Dialogue_Daggerfall_DemoNoSteps";

                // November's talk window answers a picked registered topic with no reply (its handler 0x24303
                // returns at 0x24568: DF-QUEST-CONVERSATIONS read/demo1995/GUILD-TOPICS.md); October's is not read.
                noReplyKey = release.November1995 ? "Dialogue_Daggerfall_DemoNoReply" : null;
            }
            else if (release.Retail.HasValue)
            {
                var quests = DaggerfallQuestFile.EnumerateNames(dataRoot);
                emptyKey = quests.Count == 0 ? "Dialogue_Daggerfall_NoQuestFiles" : "Dialogue_Daggerfall_NoOffers";
                conversations = release.ReadConversations(dataRoot, quests, cancellationToken);
            }
        }

        var view = Build(conversations, records.GenericRecords, strings, noReplyKey, cancellationToken);
        view.EmptyStatusKey = emptyKey;
        return view;
    }

    /// <summary>
    ///     Only the projection assigns view IDs. Every destination belongs to the same quest. A named topic with no
    ///     written line takes <paramref name="noReplyKey" />, when given, as its end line (EmptyStepKey).
    /// </summary>
    internal static DaggerfallDialogueView Build(List<DaggerfallQuestConversation> conversations,
        IReadOnlyList<GenericEsmRecord> records, IStringCatalog strings, string? noReplyKey = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(conversations);
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(strings);
        cancellationToken.ThrowIfCancellationRequested();
        var questRecords = records.Where(r => r.RecordType == DaggerfallRecordSource.QuestRecordType)
            .ToLookup(r => r.FormId);
        var ids = new ClassicDialogueIds();
        var quests = new Dictionary<uint, QuestDialogueNode>();
        var editors = new Dictionary<uint, string>();
        var names = new Dictionary<uint, string>();
        foreach (var quest in conversations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (quest.Steps.Count == 0)
            {
                continue;
            }

            var questId = ids.Next();
            var recordId = DaggerfallRecordSource.QuestFormId(quest.Stem);
            var editorId = ClassicRecordNaming.ToEditorId(quest.Stem);
            var candidates = questRecords[recordId];
            var record = candidates.Count() == 1 ? candidates.First() : null;
            if (!string.Equals(record?.EditorId, editorId, StringComparison.OrdinalIgnoreCase)) record = null;
            var title = record?.FullName;
            if (string.IsNullOrWhiteSpace(title))
            {
                // The 1995 programs can name the quest. A retail offer supplies the opening words instead.
                title = quest.Title == quest.Stem && quest.Steps[0].Variants.FirstOrDefault() is { Length: > 0 } opening
                    ? ClassicRecordNaming.Summarize(opening)
                    : quest.Title;
            }

            var listed = new List<TopicDialogueNode>(quest.Steps.Count);
            var byMessage = new Dictionary<int, TopicDialogueNode>();
            foreach (var step in quest.Steps)
            {
                var id = ids.Next();
                var name = step.Label.Resolve(strings);
                var detail = new DaggerfallDialogueTopic
                {
                    Quest = quest,
                    Step = step,
                    RecordId = record?.FormId,
                    Strings = strings,
                    Order = listed.Count + 1,
                    EmptyStepKey = step.Variants.Count == 0 ? noReplyKey : null
                };
                var node = new TopicDialogueNode
                {
                    TopicFormId = id,
                    TopicName = name,
                    Topic = new DialogTopicRecord
                    {
                        FormId = id,
                        FullName = name,
                        QuestFormId = questId,
                        Classic = detail
                    }
                };
                byMessage.Add(step.MessageId, node);
                listed.Add(node);
                foreach (var variant in step.Variants)
                {
                    var info = new DialogueRecord
                    {
                        FormId = ids.Next(),
                        TopicFormId = id,
                        QuestFormId = questId,
                        Responses = [new DialogueResponse { Text = variant, ResponseNumber = 1 }],
                        Classic = new DaggerfallDialogueLine { Topic = detail, Ordinal = node.InfoChain.Count + 1 }
                    };
                    node.InfoChain.Add(new InfoDialogueNode { Info = info });
                }
            }

            foreach (var step in quest.Steps)
            {
                foreach (var target in step.NextMessages)
                {
                    if (byMessage.TryGetValue(target, out var destination))
                    {
                        foreach (var source in byMessage[step.MessageId].InfoChain)
                        {
                            source.ChoiceTopics.Add(destination);
                        }
                    }
                }
            }

            editors[questId] = quest.Stem;
            names[questId] = title;
            quests.Add(questId, new QuestDialogueNode
            {
                QuestFormId = questId,
                QuestName = title,
                Topics = listed
            });
        }

        return new DaggerfallDialogueView(new DialogueTreeResult { QuestTrees = quests, OrphanTopics = [] },
            new FormIdResolver(editors, names));
    }
}
