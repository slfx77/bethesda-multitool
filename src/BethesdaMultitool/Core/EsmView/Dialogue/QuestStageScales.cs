using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     Each quest's stored stage indexes, the scale a story key is read on (<see cref="StageKey" />). The typed quests'
///     stages (QuestRecord.Stages) where a parse fills them; Oblivion's from each QUST GenericEsmRecord's stored INDX
///     subrecords, since the schema parser that reads Oblivion fills no typed quest (as LoadOrderStartFactsReader reads
///     Oblivion's quest flags). A FormID listed twice keeps the record listed LAST, the winner: a merged collection
///     holds one record per FormID (RecordCollection.MergeWith's MergeList puts the later plugin's record in place of
///     the base's), so only a FormID stored twice in one plugin reaches this rule (STORY-OB fix list N1).
/// </summary>
internal sealed class QuestStageScales
{
    /// <summary>No quest: every key is none.</summary>
    internal static readonly QuestStageScales None = new(new Dictionary<uint, int[]>());

    private readonly Dictionary<uint, int[]> _stages;
    private readonly Dictionary<string, int[]> _journals;

    private QuestStageScales(Dictionary<uint, int[]> stages, bool bigEndianQuests = false,
        Dictionary<string, int[]>? journals = null)
    {
        _stages = stages;
        BigEndianQuests = bigEndianQuests;
        _journals = journals ?? new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     A Morrowind journal's entry indexes in the tree's order (case ignored), or null when no Journal topic of
    ///     that name was read.
    /// </summary>
    internal IReadOnlyList<int>? ForJournal(string? journal) =>
        journal is not null && _journals.TryGetValue(journal, out var indexes) ? indexes : null;

    /// <summary>
    ///     Whether the parse holds a big-endian (Xbox 360) quest: its stages are not read here (the QUST records are
    ///     skipped below), so story order is not built for it and DialogueStoryChain.Arrange gives it no rule, which
    ///     keeps today's order and note (second fix list A2).
    /// </summary>
    internal bool BigEndianQuests { get; }

    /// <summary>The quest's stored stage indexes in stored order, or null when the quest is not read.</summary>
    internal IReadOnlyList<int>? For(uint? quest) =>
        quest is { } id && _stages.TryGetValue(id, out var stages) ? stages : null;

    /// <summary>
    ///     The scales of a parse: the typed quests', then, for Oblivion, the QUST records' stored INDX subrecords (a
    ///     big-endian record, or one whose subrecords cannot be read, is left out: its responses get no key). Call it
    ///     while the plugin is open. With <paramref name="journals" /> (the dialogue tree the tab shows; for Morrowind
    ///     the merged view's) each Journal topic's entry indexes too (<see cref="FromJournalTree" />).
    /// </summary>
    internal static QuestStageScales Read(RecordCollection records, DialogueTreeResult? journals = null)
    {
        ArgumentNullException.ThrowIfNull(records);
        var journalIndexes = FromJournalTree(journals);
        var bigEndian = records.Quests.Any(quest => quest.IsBigEndian) ||
                        records.GenericRecords.Any(record => record.IsBigEndian && record.RecordType == "QUST");
        var stages = new Dictionary<uint, int[]>();
        foreach (var quest in records.Quests)
        {
            stages[quest.FormId] = [.. quest.Stages.Select(stage => stage.Index)];
        }

        if (records.Game != BethesdaGame.Oblivion)
        {
            return new QuestStageScales(stages, bigEndian, journalIndexes);
        }

        var read = new List<(uint FormId, IReadOnlyList<RawSubrecord> Subrecords)>();
        foreach (var record in records.GenericRecords)
        {
            if (record.IsBigEndian || record.RecordType != "QUST" || stages.ContainsKey(record.FormId))
            {
                continue;
            }

            if (record.ReadSubrecords() is { } subrecords)
            {
                read.Add((record.FormId, subrecords));
            }
        }

        foreach (var (formId, indexes) in FromOblivionSubrecords(read))
        {
            stages.TryAdd(formId, indexes);
        }

        return new QuestStageScales(stages, bigEndian, journalIndexes);
    }

    /// <summary>
    ///     Scales from (quest, stages) pairs, as a parse would give them; a quest listed twice keeps the last.
    /// </summary>
    internal static QuestStageScales From(IEnumerable<(uint Quest, IEnumerable<int> Stages)> quests,
        IEnumerable<(string Journal, IEnumerable<int> Indexes)>? journals = null)
    {
        ArgumentNullException.ThrowIfNull(quests);
        var stages = new Dictionary<uint, int[]>();
        foreach (var (quest, indexes) in quests)
        {
            stages[quest] = [.. indexes];
        }

        var journalIndexes = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var (journal, indexes) in journals ?? [])
        {
            journalIndexes[journal] = [.. indexes];
        }

        return new QuestStageScales(stages, journals: journalIndexes);
    }

    /// <summary>
    ///     Each Morrowind Journal topic of <paramref name="tree" /> (DialogTopicRecord.Tes3DialogType Journal) by its
    ///     name, case ignored: its responses' entry indexes (Tes3InfoDetail.DispositionOrIndex, the DATA index of a
    ///     journal entry) in the tree's order; a name listed twice keeps the last. Empty without a tree.
    /// </summary>
    internal static Dictionary<string, int[]> FromJournalTree(DialogueTreeResult? tree)
    {
        var result = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
        if (tree is null)
        {
            return result;
        }

        foreach (var topic in tree.OrphanTopics.Concat(tree.QuestTrees.Values.SelectMany(quest => quest.Topics)))
        {
            if (topic.Topic?.Tes3DialogType != Tes3DialogType.Journal ||
                (topic.TopicName ?? topic.Topic?.EditorId) is not { Length: > 0 } name)
            {
                continue;
            }

            result[name] =
            [
                .. topic.InfoChain.Select(node => node.Info.Tes3?.DispositionOrIndex).OfType<int>()
            ];
        }

        return result;
    }

    /// <summary>
    ///     Oblivion's QUST layout (xEdit wbDefinitionsTES4.pas, little-endian): each INDX is one stage, its index a
    ///     signed 16-bit value (an INDX shorter than 2 bytes is skipped). A FormID listed twice keeps the last.
    /// </summary>
    internal static Dictionary<uint, int[]> FromOblivionSubrecords(
        IEnumerable<(uint FormId, IReadOnlyList<RawSubrecord> Subrecords)> quests)
    {
        ArgumentNullException.ThrowIfNull(quests);
        var result = new Dictionary<uint, int[]>();
        foreach (var (formId, subrecords) in quests)
        {
            var indexes = new List<int>();
            foreach (var subrecord in subrecords)
            {
                if (subrecord.Signature == "INDX" && subrecord.Data.Length >= 2)
                {
                    indexes.Add(BinaryPrimitives.ReadInt16LittleEndian(subrecord.Data));
                }
            }

            result[formId] = [.. indexes];
        }

        return result;
    }
}
