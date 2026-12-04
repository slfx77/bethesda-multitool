using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing;

/// <summary>Stored SCRO/SCRV tables used to reconstruct one rebased stage in the selected view's namespace.</summary>
internal sealed record QuestStageReferenceOrigin(List<uint>[] Tables, Func<uint, uint?> MapFormId)
{
    internal static bool NeedsMapping(DialogueResultScript script) =>
        !script.IsDmpDerived && string.IsNullOrEmpty(script.SourceText) &&
        script.CompiledData is { Length: > 0 } && script.ReferencedObjects.Count > 0;

    internal static QuestStageReferenceOrigin For(QuestStageEntry entry, Func<uint, uint?> map)
    {
        return entry.ReferenceOrigin is { } earlier
            ? new(earlier.Tables, local => earlier.MapFormId(local) is { } id ? map(id) : null)
            : new(entry.ResultScripts.Select(script => new List<uint>(script.ReferencedObjects)).ToArray(), map);
    }

    // An identity file needs no record rebase, but its cached names predate the merge. Copy just the affected
    // quest entries. In particular, never force lazy schema trees or clone a base game's other records here.
    internal static RecordCollection AttachToIdentityFile(RecordCollection records, Func<uint, uint?> map)
    {
        if (records.Game is not (BethesdaGame.Oblivion or BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas))
        {
            return records;
        }

        var quests = records.Quests;
        for (var i = 0; i < quests.Count; i++)
        {
            var quest = quests[i];
            var stages = quest.StageEntries;
            for (var j = 0; j < stages.Count; j++)
            {
                var entry = stages[j];
                if (entry.ResultScripts.Any(NeedsMapping))
                {
                    if (ReferenceEquals(stages, quest.StageEntries)) stages = [.. stages];
                    stages[j] = entry with { ReferenceOrigin = For(entry, map) };
                }
            }
            if (!ReferenceEquals(stages, quest.StageEntries))
            {
                if (ReferenceEquals(quests, records.Quests)) quests = [.. quests];
                quests[i] = quest with { StageEntries = stages };
            }
        }

        var generic = records.GenericRecords;
        if (records.Game == BethesdaGame.Oblivion)
        {
            for (var i = 0; i < generic.Count; i++)
            {
                var record = generic[i];
                if (record.RecordType is "QUST" or "SCPT" or "INFO" &&
                    StoredSubrecordOrigin.For(record, static id => id, map) is { } origin)
                {
                    if (ReferenceEquals(generic, records.GenericRecords)) generic = [.. generic];
                    generic[i] = record with { RebasedOrigin = origin };
                }
            }
        }
        return ReferenceEquals(quests, records.Quests) && ReferenceEquals(generic, records.GenericRecords)
            ? records : records with { Quests = quests, GenericRecords = generic };
    }
}
