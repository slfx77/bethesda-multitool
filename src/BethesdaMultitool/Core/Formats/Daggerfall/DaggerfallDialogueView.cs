using System.Security.Cryptography;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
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

    /// <summary>Reads only the opened install, on the tab's worker.</summary>
    internal static DaggerfallDialogueView Read(string path, RecordCollection records, IStringCatalog strings,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(strings);
        cancellationToken.ThrowIfCancellationRequested();
        var recordIds = records.GenericRecords.Where(r => r.RecordType == DaggerfallRecordSource.QuestRecordType)
            .Select(r => r.FormId).ToHashSet();
        (GameProfile Profile, string Root)? install = Directory.Exists(path) &&
            ClassicGameLocator.DetectFromDirectory(path) is { } profile
            ? (profile, path)
            : ClassicGameLocator.DetectRootForFile(path);
        var root = install is { } hit && hit.Profile.Game == BethesdaGame.Daggerfall ? hit.Root : null;
        var dataRoot = root is null ? null : HostPath.TryResolveExisting(root, "ARENA2");
        var executable = root is null ? null : HostPath.TryResolveExisting(root, "FALL.EXE");
        var emptyKey = "Dialogue_Daggerfall_UnknownRelease";
        string? noReplyKey = null;
        List<DaggerfallQuestConversation> conversations = [];
        if (dataRoot is not null && Directory.Exists(dataRoot) && executable is not null && File.Exists(executable))
        {
            using var stream = File.OpenRead(executable);
            var digest = Convert.ToHexString(SHA256.HashData(stream));
            var build = digest switch
            {
                "EE37D9E5AB6FDF052B6968C52E03E4149BBFE51A199613FB5E837F48CB062B53" => DaggerfallQbnBuild.Release10,
                "082F8895A5BDED329A21925973F454BC76DD6EABFF875C7C00AE2AF6BBA4EABF" => DaggerfallQbnBuild.Release10,
                "CE9DADCC3C8EF03E3A00D5A7A4DB1A0C0D6E91868B1E15B895300B451E765C79" => DaggerfallQbnBuild.Release10,
                "0C89487DC2E08F5A811C548D509D873FC7C868C6AB5B191CDCA087CCFF4C1BEA" => DaggerfallQbnBuild.Release107,
                _ => (DaggerfallQbnBuild?)null
            };
            var november1995 = digest == "A80723517F6116E7F9ED9C9E123754874026E480B67EED47151016D5C8F825EA";
            if (digest == "46A09D11930E79455839F5BAC3B9EA043D24FF9FE32750BBB0221891767AF975" || november1995)
            {
                conversations.AddRange(DaggerfallDemoConversations.Read(dataRoot, cancellationToken));
                emptyKey = "Dialogue_Daggerfall_DemoNoSteps";

                // November's talk window answers a picked registered topic with no reply (its handler 0x24303
                // returns at 0x24568: DF-QUEST-CONVERSATIONS read/demo1995/GUILD-TOPICS.md); October's is not read.
                noReplyKey = november1995 ? "Dialogue_Daggerfall_DemoNoReply" : null;
            }
            else if (build is { } known)
            {
                var quests = DaggerfallQuestFile.EnumerateNames(dataRoot);
                emptyKey = quests.Count == 0 ? "Dialogue_Daggerfall_NoQuestFiles" : "Dialogue_Daggerfall_NoOffers";
                conversations.AddRange(DaggerfallQuestConversation.ReadOffers(dataRoot, quests, known,
                    cancellationToken));
            }
        }

        var view = Build(conversations, recordIds, strings, noReplyKey, cancellationToken);
        view.EmptyStatusKey = emptyKey;
        return view;
    }

    /// <summary>
    ///     Only the projection assigns view IDs. Every destination belongs to the same quest. A named topic with no
    ///     written line takes <paramref name="noReplyKey" />, when given, as its end line (EmptyStepKey).
    /// </summary>
    internal static DaggerfallDialogueView Build(List<DaggerfallQuestConversation> conversations,
        HashSet<uint> questRecordIds, IStringCatalog strings, string? noReplyKey = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(conversations);
        ArgumentNullException.ThrowIfNull(questRecordIds);
        ArgumentNullException.ThrowIfNull(strings);
        cancellationToken.ThrowIfCancellationRequested();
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
                    RecordId = questRecordIds.Contains(recordId) ? recordId : null,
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
            names[questId] = quest.Title;
            quests.Add(questId, new QuestDialogueNode
            {
                QuestFormId = questId,
                QuestName = quest.Title,
                Topics = listed
            });
        }

        return new DaggerfallDialogueView(new DialogueTreeResult { QuestTrees = quests, OrphanTopics = [] },
            new FormIdResolver(editors, names));
    }
}
