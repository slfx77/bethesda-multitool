using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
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

    private QuestStageScales(Dictionary<uint, int[]> stages, bool bigEndianQuests = false)
    {
        _stages = stages;
        BigEndianQuests = bigEndianQuests;
    }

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
    ///     while the plugin is open.
    /// </summary>
    internal static QuestStageScales Read(RecordCollection records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var bigEndian = records.Quests.Any(quest => quest.IsBigEndian) ||
                        records.GenericRecords.Any(record => record.IsBigEndian && record.RecordType == "QUST");
        var stages = new Dictionary<uint, int[]>();
        foreach (var quest in records.Quests)
        {
            stages[quest.FormId] = [.. quest.Stages.Select(stage => stage.Index)];
        }

        if (records.Game != BethesdaGame.Oblivion)
        {
            return new QuestStageScales(stages, bigEndian);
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

        return new QuestStageScales(stages, bigEndian);
    }

    /// <summary>
    ///     Scales from (quest, stages) pairs, as a parse would give them; a quest listed twice keeps the last.
    /// </summary>
    internal static QuestStageScales From(IEnumerable<(uint Quest, IEnumerable<int> Stages)> quests)
    {
        ArgumentNullException.ThrowIfNull(quests);
        var stages = new Dictionary<uint, int[]>();
        foreach (var (quest, indexes) in quests)
        {
            stages[quest] = [.. indexes];
        }

        return new QuestStageScales(stages);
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
