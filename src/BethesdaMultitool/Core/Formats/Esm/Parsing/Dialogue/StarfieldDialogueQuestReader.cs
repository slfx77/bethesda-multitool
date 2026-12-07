using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing.Dialogue;

/// <summary>Starfield QUST fields used by the dialogue tree and quest details.</summary>
internal static class StarfieldDialogueQuestReader
{
    public static QuestRecord Read(DetectedMainRecord record, string? editorId, IReadOnlyList<RawSubrecord> subs,
        RecordParserContext context)
    {
        var quest = new QuestRecord
        {
            FormId = record.FormId,
            EditorId = editorId,
            Offset = record.Offset,
            IsBigEndian = record.IsBigEndian
        };
        var stageIndex = -1;
        var firstEntry = 0;
        var entryOrdinal = 0;
        var objectiveIndex = -1;
        var readingAliases = false;
        List<DialogueCondition>? conditions = quest.Conditions;
        var siblings = new ConditionStringSiblingBinder();

        foreach (var sub in subs)
        {
            if (siblings.TryConsume(sub.Signature, sub.Data))
            {
                continue;
            }

            switch (sub.Signature)
            {
                case "ANAM": // Next Alias ID opens the aliases, which contain their own conditions and names.
                    readingAliases = true;
                    break;
                case "FULL" when !readingAliases:
                    quest = quest with { FullName = context.ReadFullName(sub.Data) };
                    break;
                case "DNAM" when !readingAliases && sub.Data.Length == 12:
                    var flags = BinaryUtils.ReadUInt32(sub.Data, 0, record.IsBigEndian);
                    quest = quest with { Flags = (byte)(flags & 0xFF), Priority = sub.Data[4] };
                    break;
                case "NEXT": // Story Manager conditions follow the dialogue conditions.
                case "QSRD": // Reward conditions have a different owner from a stage log.
                    conditions = null;
                    break;
                case "INDX" when !readingAliases:
                    conditions = null;
                    objectiveIndex = -1;
                    stageIndex = -1;
                    entryOrdinal = 0;
                    if (sub.Data.Length == 4)
                    {
                        stageIndex = quest.Stages.Count;
                        var index = BinaryUtils.ReadUInt16(sub.Data, 0, record.IsBigEndian);
                        quest.Stages.Add(new QuestStage { Index = index });
                        firstEntry = quest.StageEntries.Count;
                        quest.StageEntries.Add(new QuestStageEntry { StageIndex = index });
                    }

                    break;
                case "QSDT" when stageIndex >= 0 && !readingAliases && sub.Data.Length == 1:
                    var stage = quest.Stages[stageIndex];
                    var entry = new QuestStageEntry
                    {
                        StageIndex = stage.Index,
                        EntryOrdinal = ++entryOrdinal,
                        Flags = sub.Data[0]
                    };
                    if (entryOrdinal == 1)
                    {
                        quest.StageEntries[firstEntry] = entry;
                    }
                    else
                    {
                        quest.StageEntries.Add(entry);
                    }
                    quest.Stages[stageIndex] = stage with { Flags = entry.Flags, Conditions = entry.Conditions, LogEntry = null };
                    conditions = entry.Conditions;
                    break;
                case "CNAM" when stageIndex >= 0 && !readingAliases && entryOrdinal > 0 && conditions is not null:
                    var log = context.ReadDescription(sub.Data);
                    quest.StageEntries[^1] = quest.StageEntries[^1] with { LogText = log };
                    quest.Stages[stageIndex] = quest.Stages[stageIndex] with { LogEntry = log };
                    break;
                case "QOBJ" when !readingAliases:
                    stageIndex = -1;
                    objectiveIndex = -1;
                    conditions = null;
                    if (sub.Data.Length == 2)
                    {
                        objectiveIndex = quest.Objectives.Count;
                        quest.Objectives.Add(new QuestObjective
                        {
                            Index = BinaryUtils.ReadUInt16(sub.Data, 0, record.IsBigEndian)
                        });
                    }

                    break;
                case "NNAM" when objectiveIndex >= 0 && !readingAliases:
                    quest.Objectives[objectiveIndex] = quest.Objectives[objectiveIndex] with
                    {
                        DisplayText = context.ReadFullName(sub.Data)
                    };
                    break;
                case "CTDA" when !readingAliases && conditions is not null && sub.Data.Length == 32:
                    if (CtdaParser.TryDecode(sub.Data, record.IsBigEndian, out var condition, out _))
                    {
                        conditions.Add(condition);
                        siblings.Begin(conditions);
                    }

                    break;
            }
        }

        return quest;
    }
}
