using System.Buffers.Binary;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.Script;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation;

/// <summary>
///     What the Quest view reads from one QUST record: its identity, DATA flags and priority, SCRI, its stage log
///     entries (QuestStageEntryReader, with each entry's conditions), its objectives, and the speakers the record model
///     carries (QuestRecord.RelatedNpcFormIds, the app's dialogue reverse lookup; empty for a schema record).
/// </summary>
internal sealed record QuestSummarySource(
    uint FormId,
    string? EditorId,
    string? FullName,
    byte? Flags,
    byte? Priority,
    uint? ScriptFormId,
    IReadOnlyList<QuestStageEntry> Entries,
    IReadOnlyList<QuestObjective> Objectives,
    IReadOnlyList<uint> RecordSpeakers);

/// <summary>
///     Builds the Records tab's Quest view of a QUST record (DESIGN-P3 4.4) for Oblivion, Fallout 3 and New Vegas, the
///     games whose QUST stores its stage log entries and their scripts (QuestStageEntryReader.ScriptGame); Skyrim,
///     Fallout 4, Fallout 76 and Starfield keep their fields only, and Morrowind's journal topics are not QUST
///     records. Everything shown is what the record holds, except three things that are ours and say so: "What it
///     does" is read from each entry's script SOURCE text by StageObjectiveCommands (the compiled script can differ),
///     only for the lines that name this quest; the speakers are gathered by the app; the topic count is the Quest
///     picker's. Stages are in index order, the record's own order (xEdit sorts the Stages array by index), never a
///     play order; a stage's entries keep their stored order. Condition lines are the dialogue phrases with no truth
///     (nothing is evaluated).
/// </summary>
internal static class QuestSummaryBuilder
{
    /// <summary>
    ///     Whether a game's QUST records get a Quest view: Oblivion, Fallout 3 and New Vegas. A memory dump of an
    ///     undetected game (Unknown) and every other game do not.
    /// </summary>
    internal static bool Applies(BethesdaGame game) =>
        game is BethesdaGame.Oblivion or BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas;

    /// <summary>
    ///     Whether a quest gets the Quest view: only when its record holds stage log entries. A memory dump's runtime
    ///     quest carries stages and objectives but no stage entries, so its Quest mode would show no Stages section
    ///     while Fields lists them; it keeps Fields only, as a quest that stores no stage does.
    /// </summary>
    internal static bool Offers(QuestSummarySource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return source.Entries.Count > 0;
    }

    /// <summary>
    ///     What the view reads from a record node's data: a typed QuestRecord (Fallout 3, New Vegas, memory dumps) or a
    ///     schema-decoded QUST (Oblivion), read through its stored subrecords; null for anything else, for a game the
    ///     view does not apply to, and for a schema record whose bytes cannot be re-read.
    /// </summary>
    internal static QuestSummarySource? TrySource(object? dataObject, BethesdaGame game, FormIdResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        if (!Applies(game))
        {
            return null;
        }

        if (dataObject is QuestRecord quest)
        {
            return new QuestSummarySource(quest.FormId, quest.EditorId, quest.FullName, quest.Flags, quest.Priority,
                quest.Script, quest.StageEntries, quest.Objectives, quest.RelatedNpcFormIds);
        }

        if (dataObject is not GenericEsmRecord { RecordType: "QUST" } record ||
            record.ReadSubrecords() is not { } subrecords)
        {
            return null;
        }

        // As QuestStageEntrySection.AppendFor reads a schema QUST: a record read from a memory dump keeps its label.
        return FromSubrecords(record.FormId, record.EditorId, record.FullName, subrecords, record.IsBigEndian, game,
            formId => resolver.GetEditorId(formId) ?? resolver.GetDisplayName(formId),
            record.TreeSource?.IsMemoryDumpSource == true);
    }

    /// <summary>
    ///     Reads a QUST's stored subrecords as the typed parse does (DialogueRecordHandler.ParseQuestFromAccessor):
    ///     DATA byte 0 the flags and byte 1 the priority, SCRI the script, QOBJ (int32 in the record's byte order) and
    ///     NNAM each objective, and the stage entries through QuestStageEntryReader.
    /// </summary>
    internal static QuestSummarySource FromSubrecords(uint formId, string? editorId, string? fullName,
        IReadOnlyList<RawSubrecord> subrecords, bool isBigEndian, BethesdaGame game,
        Func<uint, string?> resolveFormName, bool isDmpDerived)
    {
        ArgumentNullException.ThrowIfNull(subrecords);
        ArgumentNullException.ThrowIfNull(resolveFormName);
        byte? flags = null;
        byte? priority = null;
        uint? script = null;
        var objectives = new List<QuestObjective>();
        int? objective = null;
        string? objectiveText = null;

        void FlushObjective()
        {
            if (objective is { } index)
            {
                objectives.Add(new QuestObjective { Index = index, DisplayText = objectiveText });
            }

            objective = null;
            objectiveText = null;
        }

        foreach (var sub in subrecords)
        {
            var data = sub.Data;
            switch (sub.Signature)
            {
                case "DATA" when data.Length >= 2:
                    flags = data[0];
                    priority = data[1];
                    break;
                case "SCRI" when data.Length == 4:
                    script = RecordParserContext.ReadFormId(data, isBigEndian);
                    break;
                case "QOBJ" when data.Length >= 4:
                    FlushObjective();
                    objective = isBigEndian
                        ? BinaryPrimitives.ReadInt32BigEndian(data)
                        : BinaryPrimitives.ReadInt32LittleEndian(data);
                    break;
                case "NNAM" when objective is not null:
                    objectiveText = EsmStringUtils.ReadNullTermString(data);
                    break;
            }
        }

        FlushObjective();
        var entries = QuestStageEntryReader.Read(subrecords, isBigEndian, game, editorId, formId, resolveFormName,
            isDmpDerived);
        return new QuestSummarySource(formId, editorId, fullName, flags, priority, script, entries,
            objectives.OrderBy(item => item.Index).ToList(), []);
    }

    /// <summary>
    ///     The speakers the view lists: the record model's own list when it has one (QuestRecord.RelatedNpcFormIds),
    ///     else the speakers of the lines the Quest picker lists under the quest, in the picker's order; each once.
    /// </summary>
    internal static IReadOnlyList<uint> SpeakersOf(QuestSummarySource source, DialogueQuestTopicGroup? group)
    {
        ArgumentNullException.ThrowIfNull(source);
        IEnumerable<uint> speakers = source.RecordSpeakers.Count > 0 || group is null
            ? source.RecordSpeakers
            : group.Topics.SelectMany(topic => topic.Lines)
                .Select(line => line.Info.SpeakerFormId ?? 0);
        return speakers.Where(id => id != 0).Distinct().ToList();
    }

    /// <summary>
    ///     The view of one quest. The context gives the game, the names (its resolver), the condition phrases and the
    ///     display language; its new-game state and rules are not used (no line carries a truth).
    /// </summary>
    /// <param name="source">What the record holds.</param>
    /// <param name="context">The dialogue condition context of the load order.</param>
    /// <param name="speakers">The speakers to list (<see cref="SpeakersOf" />).</param>
    /// <param name="topicCount">The Quest picker's topic count for the quest, or null when it is not known.</param>
    internal static QuestSummary Build(QuestSummarySource source, ResponseWhenContext context,
        IReadOnlyList<uint> speakers, int? topicCount)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(speakers);
        var s = context.Strings;
        var resolver = context.Resolver;
        var title = !string.IsNullOrWhiteSpace(source.FullName)
            ? source.FullName
            : source.EditorId ?? $"0x{source.FormId:X8}";
        bool? startGameEnabled = source.Flags is { } questFlags ? (questFlags & 0x01) != 0 : null;
        uint? scriptFormId = source.ScriptFormId is > 0 ? source.ScriptFormId : null;
        var script = scriptFormId is { } scriptId
            ? resolver.GetBestNameWithRefChain(scriptId) ?? $"0x{scriptId:X8}"
            : null;

        var facts = new List<QuestFact>();
        if (startGameEnabled == true)
        {
            facts.Add(new QuestFact(s.GetString("Quest_StartGameEnabled"), null, null,
                s.GetString("Quest_XEditLabelNote")));
        }

        if (source.Priority is { } priority)
        {
            facts.Add(new QuestFact(s.GetString("Quest_Priority"), priority.ToString(s.Culture), null, null));
        }

        if (script is not null)
        {
            facts.Add(new QuestFact(s.GetString("Quest_Script"), script, scriptFormId, null));
        }

        var stages = source.Entries
            .GroupBy(entry => entry.StageIndex)
            .OrderBy(group => group.Key)
            .Select(group => new QuestStageView(group.Key,
                group.Select(entry => Entry(entry, source.EditorId, context)).ToList()))
            .ToList();
        var objectives = source.Objectives
            .OrderBy(item => item.Index)
            .Select(item => new QuestObjectiveView(item.Index,
                string.IsNullOrEmpty(item.DisplayText) ? null : item.DisplayText))
            .ToList();
        var speakerViews = speakers
            .Where(id => id != 0)
            .Distinct()
            .Select(id => new QuestSpeakerView(id, resolver.GetBestNameWithRefChain(id) ?? $"0x{id:X8}"))
            .ToList();

        var rows = Rows(stages, objectives, speakerViews, topicCount, source.FormId, s);
        return new QuestSummary(title, source.EditorId, startGameEnabled, source.Priority, script, scriptFormId,
            facts, stages, objectives, speakerViews, topicCount, source.FormId, rows);
    }

    /// <summary>
    ///     What a stage script's source text does to this quest, in words, in its order: each recognized line that
    ///     names the quest by its Editor ID (letter case ignored); a line inside an if block says so.
    /// </summary>
    internal static IReadOnlyList<string> WhatItDoes(IEnumerable<DialogueResultScript> scripts, string? questEditorId,
        BethesdaGame game, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(scripts);
        ArgumentNullException.ThrowIfNull(strings);
        if (string.IsNullOrEmpty(questEditorId))
        {
            return [];
        }

        return scripts
            .SelectMany(script => StageObjectiveCommands.Read(script.SourceText, game))
            .Where(command => string.Equals(command.Quest, questEditorId, StringComparison.OrdinalIgnoreCase))
            .Select(command => Word(command, strings))
            .ToList();
    }

    private static QuestEntryView Entry(QuestStageEntry entry, string? questEditorId, ResponseWhenContext context)
    {
        var lines = ConditionGroups.Split(entry.Conditions)
            .Select(group => new ConditionLine(
                ConditionPhrases.Group(entry.Conditions.GetRange(group.Start, group.Count), context), null))
            .ToList();
        var flags = QuestStageFlagNames.Words(entry.Flags, context.Game)
            .Select(word => word.LabelKey is { } key
                ? new QuestFlagWord(context.Strings.GetString(key), true)
                : new QuestFlagWord(
                    context.Strings.Format("Quest_StageFlag_Value", word.Value.ToString(context.Strings.Culture)),
                    false))
            .ToList();
        return new QuestEntryView(entry.EntryOrdinal, string.IsNullOrEmpty(entry.LogText) ? null : entry.LogText,
            lines, WhatItDoes(entry.ResultScripts, questEditorId, context.Game, context.Strings), flags);
    }

    private static string Word(StageCommand command, IStringCatalog strings)
    {
        var number = command.Number?.ToString(strings.Culture);
        var word = command.Kind switch
        {
            StageCommandKind.ShowsObjective => strings.Format("Quest_ShowsObjective", number),
            StageCommandKind.HidesObjective => strings.Format("Quest_HidesObjective", number),
            StageCommandKind.CompletesObjective => strings.Format("Quest_CompletesObjective", number),
            StageCommandKind.ReopensObjective => strings.Format("Quest_ReopensObjective", number),
            StageCommandKind.CompletesAllObjectives => strings.GetString("Quest_CompletesAllObjectives"),
            StageCommandKind.SetsStage => strings.Format("Quest_SetsStage", number),
            StageCommandKind.CompletesQuest => strings.GetString("Quest_CompletesQuest"),
            _ => throw new ArgumentOutOfRangeException(nameof(command), command.Kind, null)
        };
        return command.InsideIf ? strings.Format("Quest_InsideIf", word) : word;
    }

    private static List<QuestViewRow> Rows(List<QuestStageView> stages, List<QuestObjectiveView> objectives,
        List<QuestSpeakerView> speakers, int? topicCount, uint questFormId, IStringCatalog s)
    {
        var culture = s.Culture;
        var rows = new List<QuestViewRow>();
        if (stages.Count > 0)
        {
            rows.Add(new QuestViewRow(QuestViewRowKind.SectionHeader, s.GetString("Quest_Stages"))
            {
                CountText = stages.Count.ToString(culture)
            });
        }

        foreach (var stage in stages)
        {
            var index = stage.Index.ToString(culture);
            for (var i = 0; i < stage.Entries.Count; i++)
            {
                rows.Add(EntryRow(stage, stage.Entries[i], i == 0, index, s));
            }
        }

        if (objectives.Count > 0)
        {
            rows.Add(new QuestViewRow(QuestViewRowKind.SectionHeader, s.GetString("Quest_Objectives"))
            {
                CountText = objectives.Count.ToString(culture)
            });
            foreach (var objective in objectives)
            {
                var index = objective.Index.ToString(culture);
                rows.Add(new QuestViewRow(QuestViewRowKind.Objective, s.Format("Quest_RowName_Objective", index))
                {
                    Number = index,
                    Text = objective.Text
                });
            }
        }

        if (speakers.Count > 0)
        {
            rows.Add(new QuestViewRow(QuestViewRowKind.Speakers, s.GetString("Quest_Speakers"))
            {
                Text = string.Join(", ", speakers.Select(speaker => speaker.Name)),
                Speakers = speakers
            });
        }

        if (topicCount is { } topics)
        {
            rows.Add(new QuestViewRow(QuestViewRowKind.Dialogue, s.GetString("Quest_Dialogue"))
            {
                Text = topics == 1
                    ? s.GetString("Quest_TopicCountOne")
                    : s.Format("Quest_TopicCount", topics.ToString(culture)),
                QuestFormId = questFormId
            });
        }

        return rows;
    }

    private static QuestViewRow EntryRow(QuestStageView stage, QuestEntryView entry, bool first, string index,
        IStringCatalog s)
    {
        var culture = s.Culture;
        var several = stage.Entries.Count >= 2;
        var ordinal = entry.Ordinal.ToString(culture);
        var lead = several
            ? s.Format("Quest_RowName_StageEntry", index, ordinal)
            : s.Format("Quest_RowName_Stage", index);
        return new QuestViewRow(QuestViewRowKind.StageEntry, lead)
        {
            Number = first ? index : null,
            EntryLabel = several ? s.Format("Quest_Entry", ordinal) : null,
            Text = entry.LogText ?? s.GetString("Quest_NoLogEntry"),
            TextIsPlaceholder = entry.LogText is null,
            When = entry.Conditions,
            WhenText = entry.Conditions.Count > 0
                ? s.Format("Quest_RowName_When", string.Join("; ", entry.Conditions.Select(line => line.Text)))
                : null,
            WhatItDoesText = entry.WhatItDoes.Count > 0
                ? s.Format("Quest_WhatItDoes", string.Join(", ", entry.WhatItDoes))
                : null,
            Flags = entry.FlagWords,
            FlagText = entry.FlagWords.Count > 0 ? string.Join(", ", entry.FlagWords.Select(flag => flag.Text)) : null,
            StartsStage = first
        };
    }
}
