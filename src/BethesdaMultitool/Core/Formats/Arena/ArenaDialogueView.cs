using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>Arena's six shop and informant tables as the Dialogue tab's topics and response rows.</summary>
internal sealed class ArenaDialogueView(DialogueTreeResult tree, FormIdResolver names) : IClassicDialogueView
{
    private const uint IdsPerTable = 512;
    private const uint FirstRowOffset = 1 + ArenaHaggleText.ArtifactCount * ArenaHaggleText.SituationCount;

    public DialogueTreeResult Tree { get; } = tree;
    public FormIdResolver Names { get; } = names;

    // The files contain no individual speaker IDs. Every topic and row is in the regular tree index.
    public string? SpeakerDetail(uint speakerFormId) => null;
    public void AddTo(Dictionary<uint, TopicDialogueNode> index) => ArgumentNullException.ThrowIfNull(index);

    internal static ArenaDialogueView Read(string path, IStringCatalog strings,
        CancellationToken cancellationToken = default) =>
        Build(ArenaDialogueInstall.Read(path, cancellationToken), strings, cancellationToken);

    internal static ArenaDialogueView Build(IReadOnlyList<ArenaHaggleText> tables, IStringCatalog strings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tables);
        ArgumentNullException.ThrowIfNull(strings);
        cancellationToken.ThrowIfCancellationRequested();
        var tree = new DialogueTreeResult();
        var editors = new Dictionary<uint, string>();
        var names = new Dictionary<uint, string>();
        foreach (var table in tables.OrderBy(table => table.Kind))
        {
            // Each engine file selector owns 512 IDs. Within it, offset 0 is the table, 1..80
            // are the possible topics and 81..320 the stored rows. A missing sibling, display
            // language change or new text in an existing slot leaves Back/Forward targets intact.
            var tableId = ClassicDialogueIds.Base + 1 + ((uint)table.Kind - 1) * IdsPerTable;
            var name = strings.GetString(KindKey(table.Kind));
            var quest = new QuestDialogueNode { QuestFormId = tableId, QuestName = name };
            tree.QuestTrees.Add(tableId, quest);
            names.Add(tableId, name);
            editors.Add(tableId, ArenaHaggleText.FileNameFor(table.Kind));
            var rowsPerTopic = table.IsInformant
                ? ArenaHaggleText.VariantCount
                : ArenaHaggleText.BandCount * ArenaHaggleText.VariantCount;
            for (var first = 0; first < table.Lines.Count; first += rowsPerTopic)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var order = first / rowsPerTopic;
                int? artifact = table.IsInformant ? order / ArenaHaggleText.SituationCount : null;
                var detail = new ArenaDialogueTopic
                {
                    Kind = table.Kind,
                    Situation = order % ArenaHaggleText.SituationCount,
                    Artifact = artifact,
                    Strings = strings,
                    Order = order + 1
                };
                var topicId = tableId + 1 + (uint)order;
                var title = detail.Title;
                var topic = new TopicDialogueNode
                {
                    TopicFormId = topicId,
                    TopicName = title,
                    Topic = new DialogTopicRecord
                    {
                        FormId = topicId,
                        QuestFormId = tableId,
                        FullName = title,
                        Classic = detail
                    }
                };
                quest.Topics.Add(topic);
                for (var slot = 0; slot < rowsPerTopic; slot++)
                {
                    var index = first + slot;
                    var line = new ArenaDialogueLine
                    {
                        Topic = detail,
                        StringIndex = index,
                        Slot = slot,
                        Stored = table.Lines[index]
                    };
                    topic.InfoChain.Add(new InfoDialogueNode
                    {
                        Info = new DialogueRecord
                        {
                            FormId = tableId + FirstRowOffset + (uint)index,
                            TopicFormId = topicId,
                            QuestFormId = tableId,
                            Responses = [new DialogueResponse { ResponseNumber = 1, Text = line.DisplayText }],
                            Classic = line
                        }
                    });
                }
            }
        }

        return new ArenaDialogueView(tree, new FormIdResolver(editors, names));
    }

    private static string KindKey(ArenaHaggleKind kind) => kind switch
    {
        ArenaHaggleKind.Equip => "Dialogue_Arena_EquipmentStore",
        ArenaHaggleKind.MagesGuild => "Dialogue_Arena_MagesGuild",
        ArenaHaggleKind.Tavern => "Dialogue_Arena_Tavern",
        ArenaHaggleKind.Selling => "Dialogue_Arena_Selling",
        ArenaHaggleKind.Artifact1 => "Dialogue_Arena_Informant",
        ArenaHaggleKind.Artifact2 => "Dialogue_Arena_InformantReturn",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
    };
}
