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
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Core.Utils;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation;

/// <summary>
///     What the Quest view reads from one QUST record: its identity, DATA flags and priority, SCRI, its stage log
///     entries (QuestStageEntryReader, with each entry's conditions), its objectives (with their QSTA targets and each
///     target's conditions where the typed parse read them), the speakers the record model carries
///     (QuestRecord.RelatedNpcFormIds, the app's dialogue reverse lookup; empty for a schema record), and the quest's
///     own conditions (QuestRecord.Conditions: the CTDA before the first INDX or QOBJ; null for a schema record).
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
    IReadOnlyList<uint> RecordSpeakers,
    IReadOnlyList<DialogueCondition>? QuestConditions = null);

/// <summary>
///     Builds the Records tab's Quest view of a QUST record (DESIGN-P3 4.4) for Oblivion, Fallout 3 and New Vegas, the
///     games whose QUST stores its stage log entries and their scripts (QuestStageEntryReader.ScriptGame); Skyrim,
///     Fallout 4, Fallout 76 and Starfield keep their fields only, and Morrowind's journal topics are not QUST
///     records. Everything shown is what the record holds, except three things that are ours and say so: "What it
///     does" is read from each entry's script SOURCE text by StageObjectiveCommands (the compiled script can differ),
///     only for the lines that name this quest; the speakers are gathered by the app; the topic count is the Quest
///     picker's. Stages are in index order, the record's own order (xEdit sorts the Stages array by index), never a
///     play order; a stage's entries keep their stored order. Condition lines are the dialogue phrases with no truth
///     (nothing is evaluated): a stage entry's, the quest's own (Fallout 3 and New Vegas: the Conditions section before
///     Stages) and an objective target's (a row per QSTA after its objective, in stored order, with its flag byte in
///     xEdit's words: QUEST-CONDITIONS-GUI). The phrases are the Dialogue tab's ("Speaker" and "Listener" name the Run
///     On Subject and Target, as there), except on a target: a target's condition whose phrase would name either keeps
///     its compact text (ConditionPhrases.TargetGroup).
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
                quest.Script, quest.StageEntries, quest.Objectives, quest.RelatedNpcFormIds, quest.Conditions);
        }

        if (dataObject is not GenericEsmRecord { RecordType: "QUST" } record ||
            (record.ReadSubrecords() ?? record.RebasedOrigin?.ReadSubrecords()) is not { } subrecords)
        {
            return null;
        }

        var origin = record.RebasedOrigin;
        return FromSubrecords(record.FormId, record.EditorId, record.FullName, subrecords, record.IsBigEndian, game,
            raw => resolver.GetScriptReferenceName(raw, origin?.MapScriptReference),
            (origin?.Source ?? record.TreeSource)?.IsMemoryDumpSource == true, origin?.MapFormId);
    }

    /// <summary>
    ///     Reads a QUST's stored subrecords as the typed parse does (DialogueRecordHandler.ParseQuestFromAccessor):
    ///     DATA byte 0 the flags and byte 1 the priority, SCRI the script, QOBJ (int32 in the record's byte order) and
    ///     NNAM each objective, and the stage entries through QuestStageEntryReader.
    /// </summary>
    internal static QuestSummarySource FromSubrecords(uint formId, string? editorId, string? fullName,
        IReadOnlyList<RawSubrecord> subrecords, bool isBigEndian, BethesdaGame game,
        Func<uint, string?> resolveFormName, bool isDmpDerived, Func<uint, uint>? mapFormId = null)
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
        if (mapFormId != null)
        {
            if (script is > 0)
            {
                script = mapFormId(script.Value);
            }
            foreach (var entry in entries)
            {
                for (var i = 0; i < entry.Conditions.Count; i++)
                {
                    entry.Conditions[i] = RecordCollectionFormIdRebaser.RebaseCondition(entry.Conditions[i], game, mapFormId);
                }
            }
        }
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
        var conditions = Lines(source.QuestConditions ?? [], context, ConditionPhrases.Group);
        var objectives = source.Objectives
            .OrderBy(item => item.Index)
            .Select(item => new QuestObjectiveView(item.Index,
                string.IsNullOrEmpty(item.DisplayText) ? null : item.DisplayText,
                item.Targets.Select((target, i) => Target(target, i + 1, context)).ToList()))
            .ToList();
        var speakerViews = speakers
            .Where(id => id != 0)
            .Distinct()
            .Select(id => new QuestSpeakerView(id, resolver.GetBestNameWithRefChain(id) ?? $"0x{id:X8}"))
            .ToList();

        var rows = Rows(conditions, source.QuestConditions?.Count ?? 0, stages, objectives, speakerViews, topicCount,
            source.FormId, s);
        return new QuestSummary(title, source.EditorId, startGameEnabled, source.Priority, script, scriptFormId,
            facts, conditions, stages, objectives, speakerViews, topicCount, source.FormId, rows);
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

    /// <summary>
    ///     A condition list as lines: one per group (an OR group is one line), each the group's words by
    ///     <paramref name="phrases" /> (ConditionPhrases.Group, or TargetGroup for a target), no truth.
    /// </summary>
    private static List<ConditionLine> Lines(IReadOnlyList<DialogueCondition> conditions,
        ResponseWhenContext context,
        Func<IReadOnlyList<DialogueCondition>, ResponseWhenContext, IReadOnlyList<PhrasePart>> phrases)
    {
        return ConditionGroups.Split(conditions)
            .Select(group => new ConditionLine(
                phrases(conditions.Skip(group.Start).Take(group.Count).ToList(), context), null))
            .ToList();
    }

    /// <summary>
    ///     One QSTA target: the record's name (its own, else its base record's, else its Form ID), its conditions as
    ///     lines and its flag byte in words (<see cref="TargetFlagWords" />).
    /// </summary>
    private static QuestTargetView Target(QuestObjectiveTarget target, int ordinal, ResponseWhenContext context)
    {
        var formId = target.TargetFormId;
        var name = context.Resolver.GetBestNameWithRefChain(formId) ?? $"0x{formId:X8}";
        var lines = Lines(target.Conditions, context, ConditionPhrases.TargetGroup);
        return new QuestTargetView(ordinal, formId, name, lines, TargetFlagWords(target.Flags, context));
    }

    /// <summary>
    ///     A QSTA flag byte in words, only where xEdit's definitions in the repository name it: New Vegas
    ///     (wbDefinitionsFNV.pas line 7465) names bit 0x01 "Compass Marker Ignores Locks" in a flags byte, Fallout 3
    ///     (wbDefinitionsFO3.pas line 6763) the same words for the boolean byte's 1. Any other bit (New Vegas) or value
    ///     (Fallout 3 and the other games) is its number. xEdit's labels; the games' programs were not read for them.
    /// </summary>
    private static List<QuestFlagWord> TargetFlagWords(byte flags, ResponseWhenContext context)
    {
        var s = context.Strings;
        var words = new List<QuestFlagWord>();
        if (flags == 0)
        {
            return words;
        }

        var named = context.Game switch
        {
            BethesdaGame.FalloutNewVegas => (byte)(flags & 0x01),
            BethesdaGame.Fallout3 when flags == 0x01 => (byte)0x01,
            _ => (byte)0
        };
        if (named != 0)
        {
            words.Add(new QuestFlagWord(s.GetString("Quest_TargetFlag_IgnoresLocks"), true));
        }

        var rest = (byte)(flags & ~named);
        if (rest != 0)
        {
            words.Add(new QuestFlagWord(s.Format("Quest_StageFlag_Value", rest.ToString(s.Culture)), false));
        }

        return words;
    }

    private static QuestEntryView Entry(QuestStageEntry entry, string? questEditorId, ResponseWhenContext context)
    {
        var lines = Lines(entry.Conditions, context, ConditionPhrases.Group);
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

    private static List<QuestViewRow> Rows(List<ConditionLine> conditions, int conditionCount,
        List<QuestStageView> stages, List<QuestObjectiveView> objectives, List<QuestSpeakerView> speakers,
        int? topicCount, uint questFormId, IStringCatalog s)
    {
        var culture = s.Culture;
        var rows = new List<QuestViewRow>();
        if (conditions.Count > 0)
        {
            // The quest's own conditions first: the header counts the stored conditions, the row has a line per group.
            rows.Add(new QuestViewRow(QuestViewRowKind.SectionHeader, s.GetString("Quest_Conditions"))
            {
                CountText = conditionCount.ToString(culture)
            });
            rows.Add(new QuestViewRow(QuestViewRowKind.Conditions, s.GetString("Quest_RowName_Conditions"))
            {
                When = conditions,
                WhenText = WhenName(conditions, s)
            });
        }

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
                foreach (var target in objective.Targets)
                {
                    var ordinal = target.Ordinal.ToString(culture);
                    rows.Add(new QuestViewRow(QuestViewRowKind.ObjectiveTarget,
                        s.Format("Quest_RowName_Target", index, ordinal))
                    {
                        EntryLabel = s.Format("Quest_Target", ordinal),
                        Text = target.Name,
                        When = target.Conditions,
                        WhenText = WhenName(target.Conditions, s),
                        Flags = target.FlagWords,
                        FlagText = target.FlagWords.Count > 0
                            ? string.Join(", ", target.FlagWords.Select(flag => flag.Text))
                            : null
                    });
                }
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
            WhenText = WhenName(entry.Conditions, s),
            WhatItDoesText = entry.WhatItDoes.Count > 0
                ? s.Format("Quest_WhatItDoes", string.Join(", ", entry.WhatItDoes))
                : null,
            Flags = entry.FlagWords,
            FlagText = entry.FlagWords.Count > 0 ? string.Join(", ", entry.FlagWords.Select(flag => flag.Text)) : null,
            StartsStage = first
        };
    }

    /// <summary>"When: " and the lines joined by "; ", for a row's name; null without lines.</summary>
    private static string? WhenName(IReadOnlyList<ConditionLine> lines, IStringCatalog s) => lines.Count > 0
        ? s.Format("Quest_RowName_When", string.Join("; ", lines.Select(line => line.Text)))
        : null;
}
