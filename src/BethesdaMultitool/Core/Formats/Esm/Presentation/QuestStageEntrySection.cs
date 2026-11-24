using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Script;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation;

/// <summary>
///     A quest's Stages section with each log entry's flags, log text and result script, replacing the
///     index-and-flags list the QUST builders produce (BuildQuest, QuestProfile), so both stay byte-exact for the
///     profile parity gate. A quest without stage entries keeps the builders' section.
///     <para>
///         An Oblivion log entry's QSDT is one boolean, xEdit's "Complete Quest" (wbDefinitionsTES4.pas line 3248),
///         not a flags byte: it is shown as "Complete Quest: Yes" or "No" (another stored value as its number), as
///         the Records tab's Quest mode names it (OB-TOPIC-QUEST-SHOW, 2026-11-17).
///     </para>
///     <para>
///         A Fallout 3 or New Vegas log entry's QSDT is a flags byte, shown by xEdit's names with the byte after them
///         ("Complete Quest (0x01)"), "None" when no bit is set (RECORDS-POLISH-1; it read "0x00"). The game reaches
///         here from the caller: the typed quest routes pass the collection's (<see cref="ForQuest" />).
///     </para>
/// </summary>
internal static class QuestStageEntrySection
{
    internal const string Title = "Stages";

    /// <summary>Replaces the model's Stages section (or appends one) when there are entries.</summary>
    internal static RecordDetailModel Append(
        RecordDetailModel model, IReadOnlyList<QuestStageEntry> entries, bool isMemoryDumpInput = false,
        BethesdaGame game = BethesdaGame.Unknown, Func<QuestStageEntry, int, string?>? reconstruct = null)
    {
        if (entries.Count == 0)
        {
            return model;
        }

        var sections = model.Sections.ToList();
        var index = sections.FindIndex(section => section.Title == Title);
        var built = Build(entries, isMemoryDumpInput, game, reconstruct);
        if (index >= 0)
        {
            sections[index] = built;
        }
        else
        {
            sections.Add(built);
        }

        return model with { Sections = sections };
    }

    /// <summary>
    ///     The same for a schema-decoded QUST (Oblivion), read through the record's tree source. A game that names each
    ///     stage's Papyrus fragment in VMAD (Skyrim, Fallout 4, Fallout 76, Starfield) gets its Stages rows annotated
    ///     with the fragment instead (<see cref="PapyrusScriptSections.AnnotateStages" />).
    /// </summary>
    internal static RecordDetailModel AppendFor(
        RecordDetailModel model, GenericEsmRecord record, BethesdaGame game, FormIdResolver resolver)
    {
        if (record.RecordType != "QUST" || game == BethesdaGame.Unknown)
        {
            return model;
        }

        if (QuestStageEntryReader.ScriptGame(game) is null)
        {
            // Skyrim, Fallout 4, Fallout 76 and Starfield name each stage's Papyrus fragment in VMAD: shown on its row.
            return RecordScriptData.Read(record, game) is { Fragments: not null } data
                ? PapyrusScriptSections.AnnotateStages(model, data)
                : model;
        }

        var source = QuestSummaryBuilder.TrySource(record, game, resolver);
        var fromDump = (record.RebasedOrigin?.Source ?? record.TreeSource)?.IsMemoryDumpSource == true;
        return source == null ? model : Append(model, source.Entries, fromDump, game);
    }

    internal static RecordDetailModel ForQuest(QuestRecord quest, RecordCollection? records, FormIdResolver resolver,
        bool isMemoryDumpInput = false)
    {
        var model = RecordDetailBuilders.BuildQuest(quest, resolver, records);
        var game = records?.Game ?? BethesdaGame.Unknown;
        var entries = quest.StageEntries;
        if (isMemoryDumpInput || QuestStageEntryReader.ScriptGame(game) is not { } scriptGame ||
            !entries.Any(entry => entry.ReferenceOrigin != null))
        {
            return Append(model, entries, isMemoryDumpInput, game);
        }

        var questName = string.IsNullOrWhiteSpace(quest.EditorId) ? $"QUST_{quest.FormId:X8}" : quest.EditorId;
        var variables = records == null ? null : ConditionDisplayContext.From(records, resolver);
        return Append(model, entries, isMemoryDumpInput, game, Reconstruct);

        string? Reconstruct(QuestStageEntry entry, int index)
        {
            var script = entry.ResultScripts[index];
            if (entry.ReferenceOrigin is not { } origin || !QuestStageReferenceOrigin.NeedsMapping(script))
            {
                return script.DecompiledText;
            }

            var scriptName = $"{questName}_Stage{entry.StageIndex}_Entry{entry.EntryOrdinal}_Result_{index + 1}";
            return DialogueResultScriptParser.DecompileResultScript(script.CompiledData!, script.Variables,
                origin.Tables[index], raw => resolver.GetScriptReferenceName(raw, origin.MapFormId),
                script.IsBigEndianBytecode, scriptName,
                (raw, local) => origin.MapFormId(raw) is { } owner ? variables?.TryGetScriptVariableName(owner, local) : null,
                ScriptFunctionTables.For(scriptGame));
        }
    }

    internal static RecordDetailSection Build(
        IReadOnlyList<QuestStageEntry> entries, bool isMemoryDumpInput, BethesdaGame game = BethesdaGame.Unknown,
        Func<QuestStageEntry, int, string?>? reconstruct = null)
    {
        var perStage = entries.GroupBy(entry => entry.StageIndex)
            .ToDictionary(group => group.Key, group => group.Count());
        var expand = entries.Count <= 8;
        return new RecordDetailSection
        {
            Title = Title,
            Entries = entries.OrderBy(entry => entry.StageIndex)
                .Select(entry => new RecordDetailEntry
                {
                    Kind = RecordDetailEntryKind.List,
                    Label = Label(entry, perStage[entry.StageIndex]),
                    Items = Items(entry, isMemoryDumpInput, game, reconstruct),
                    ExpandByDefault = expand
                })
                .ToList()
        };
    }

    private static string Label(QuestStageEntry entry, int entriesInStage)
    {
        var stage = $"[{entry.StageIndex.ToString(CultureInfo.InvariantCulture)}]";
        return entry.EntryOrdinal == 0 || entriesInStage == 1
            ? stage
            : $"{stage} Log Entry {entry.EntryOrdinal.ToString(CultureInfo.InvariantCulture)}";
    }

    private static List<RecordDetailListItem> Items(QuestStageEntry entry, bool isMemoryDumpInput, BethesdaGame game,
        Func<QuestStageEntry, int, string?>? reconstruct)
    {
        var items = new List<RecordDetailListItem>();
        if (entry.EntryOrdinal == 0)
        {
            items.Add(new RecordDetailListItem { Label = "Log Entry", Value = "(this stage has no log entry)" });
            items.Add(new RecordDetailListItem { Label = "Result Script", Value = "None" });
            return items;
        }

        items.Add(game == BethesdaGame.Oblivion
            ? new RecordDetailListItem { Label = "Complete Quest", Value = CompleteQuest(entry.Flags, game) }
            : new RecordDetailListItem { Label = "Flags", Value = StageFlags(entry.Flags, game) });
        items.Add(new RecordDetailListItem
        {
            Label = "Log Entry",
            Value = string.IsNullOrEmpty(entry.LogText) ? "(none)" : entry.LogText
        });
        if (entry.ResultScripts.Count == 0)
        {
            items.Add(new RecordDetailListItem { Label = "Result Script", Value = "None" });
            return items;
        }

        for (var i = 0; i < entry.ResultScripts.Count; i++)
        {
            var script = entry.ResultScripts[i];
            var classification = ScriptSourceProvenance.Classify(script, isMemoryDumpInput);
            var text = classification.HasSourceText ? script.SourceText : reconstruct?.Invoke(entry, i) ?? script.DecompiledText;
            var heading = classification.HasSourceText || string.IsNullOrEmpty(text)
                ? classification.Label
                : $"{classification.Label}; {ScriptSourceProvenance.DecompiledTextLabel}";
            var summary = string.IsNullOrEmpty(text) ? heading : $"{heading}, {LineCount(text)}";
            if (script.IsIncompleteExecutableBundle)
            {
                summary += "; incomplete script data, not a validated, runnable script";
            }

            var label = entry.ResultScripts.Count == 1
                ? "Result Script"
                : $"Result Script {(i + 1).ToString(CultureInfo.InvariantCulture)}";
            items.Add(new RecordDetailListItem { Label = label, Value = summary });
            if (!string.IsNullOrEmpty(text))
            {
                // The script's text, marked as code at its source: a one-line script is a code block too.
                items.Add(new RecordDetailListItem { Label = "", Value = text, IsCode = true });
            }
        }

        return items;
    }

    // Oblivion's QSDT, a boolean (xEdit's wbBoolEnum), by the rule QuestStageFlagNames holds: no word for 0 ("No"),
    // Complete Quest for 1 ("Yes"), any other stored value its number.
    private static string CompleteQuest(byte value, BethesdaGame game)
    {
        return QuestStageFlagNames.Words(value, game) switch
        {
            [] => "No",
            [{ LabelKey: QuestStageFlagNames.CompleteQuestKey }] => "Yes",
            _ => value.ToString(CultureInfo.InvariantCulture)
        };
    }

    // A Fallout 3 or New Vegas log entry's QSDT flags by xEdit's names (QuestStageFlagNames.FalloutFlagsText:
    // "None", "Complete Quest (0x01)"); any other game, Unknown included, the stored byte in hex (a memory dump's
    // collection is New Vegas, MinidumpAnalyzer).
    private static string StageFlags(byte value, BethesdaGame game)
    {
        return game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas
            ? QuestStageFlagNames.FalloutFlagsText(value, game)
            : $"0x{value:X2}";
    }

    private static string LineCount(string text)
    {
        var lines = text.TrimEnd('\r', '\n').Split('\n').Length;
        return lines == 1 ? "1 line" : $"{lines.ToString(CultureInfo.InvariantCulture)} lines";
    }
}
