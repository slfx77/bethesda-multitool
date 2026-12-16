using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.SaveGame.Plugin;

/// <summary>
///     Writes the quests of a Skyrim or Fallout 4 save: a table of them, a table of who and what they involve, and,
///     with the texts of a plugin, the journal.
/// </summary>
internal sealed class PluginSaveQuestReport(PluginSaveContents contents, PluginSaveNames names)
{
    private readonly (uint Id, PluginSavedQuest Quest)[] _quests =
    [
        .. contents.Forms.Where(form => form.Type == PluginSaveForm.Quest)
            .Select(form => (contents.Resolve(form.Id), contents.ReadQuest(form)))
    ];

    public void AddTo(Dictionary<string, string> reports)
    {
        reports["quests.csv"] = PluginSaveReport.Table(
            "FormID,Plugin,Name,State,Result,Tracked,CurrentStage,StagesDone,Objectives,JournalStage,JournalEntry,Runs",
            _quests, row =>
            [
                .. PluginSaveReport.Record(contents, names, row.Id), row.Quest.State, Result(row.Quest),
                row.Quest.IsTracked ? "yes" : "", PluginSaveReport.Text(row.Quest.CurrentStage),
                string.Join(' ', row.Quest.Stages.Where(stage => stage.IsDone).Select(stage => stage.Index)),
                string.Join("; ", row.Quest.Objectives.Select(objective => $"{objective.Index} {Describe(objective)}")),
                .. Journal(row.Quest.CurrentRun), PluginSaveReport.Text(row.Quest.Runs.Count)
            ]);
        reports["quest_aliases.csv"] = PluginSaveReport.Table(
            "QuestFormID,QuestPlugin,Quest,Alias,AliasName,Kind,FormID,Plugin,Name",
            _quests.SelectMany(row => row.Quest.Aliases.Select(alias => (row.Id, Alias: alias))), row =>
            [
                .. PluginSaveReport.Record(contents, names, row.Id), PluginSaveReport.Text(row.Alias.Id),
                names.FindQuest(row.Id)?.Aliases.GetValueOrDefault(row.Alias.Id),
                row.Alias.IsLocation ? "location" : "reference",
                .. PluginSaveReport.Record(contents, names, contents.Resolve(row.Alias.Filled))
            ]);
        if (ReadJournal() is { } journal)
        {
            reports["journal.txt"] = journal;
        }
    }

    /// <summary>
    ///     The quests the player has met, the open ones first, each with its journal text and its shown objectives;
    ///     null when no plugin gives the words.
    /// </summary>
    private string? ReadJournal()
    {
        var journal = new StringBuilder();
        var unread = 0;
        foreach (var (id, quest) in _quests.OrderBy(row => row.Quest.IsCompleted))
        {
            var shown = quest.Objectives.Where(objective => objective.IsShown).ToArray();
            if (names.FindQuest(id) is not { } texts)
            {
                unread += shown.Length > 0 || quest.Runs.Any(run => run.JournalStage != 0) ? 1 : 0;
                continue;
            }

            // The stages and objectives belong to the current run; an older one keeps its journal text only.
            foreach (var run in quest.Runs.Where(run => run != quest.CurrentRun))
            {
                Add(id, Result(quest), run, texts, []);
            }

            Add(id, Result(quest), quest.CurrentRun, texts, shown);
        }

        if (journal.Length > 0 && unread > 0)
        {
            journal.AppendLine(CultureInfo.InvariantCulture, $"Quests of other plugins, not named here: {unread}");
        }

        return journal.Length > 0 ? journal.ToString() : null;

        void Add(uint id, string? result, PluginSavedQuestRun? run, PluginQuestTexts texts,
            PluginSavedObjective[] shown)
        {
            var text = run is null ? null : texts.Journal.GetValueOrDefault((run.JournalStage, run.JournalEntry));
            if (text is null && shown.Length == 0)
            {
                return;
            }

            var title = Fill(names.Find(id) ?? "", run, texts);
            journal.AppendLine(result is null ? title : $"{title} ({result})").AppendLine();
            if (text is not null)
            {
                journal.AppendLine(Fill(text, run, texts)).AppendLine();
            }

            foreach (var objective in shown)
            {
                var words = texts.Objectives.GetValueOrDefault(objective.Index) ?? PluginSaveReport.Text(objective.Index);
                var state = objective switch
                {
                    { IsCompleted: true } => " (completed)",
                    { IsFailed: true } => " (failed)",
                    _ => ""
                };
                journal.AppendLine($"* {Fill(words, run, texts)}{state}");
            }

            if (shown.Length > 0)
            {
                journal.AppendLine();
            }
        }
    }

    /// <summary>
    ///     Puts the run's names and numbers in place of the tags &lt;Alias=...&gt; and &lt;Global=...&gt;, as
    ///     <c>InstanceDataParserFunc</c> does. A tag of another kind, or one whose name is not known, stays.
    /// </summary>
    private string Fill(string text, PluginSavedQuestRun? run, PluginQuestTexts texts)
    {
        var filled = new StringBuilder();
        var from = 0;
        while (text.IndexOf('<', from) is >= 0 and var open && text.IndexOf('>', open) is >= 0 and var close)
        {
            var tag = text[(open + 1)..close].Split('=', 2);
            filled.Append(text, from, open - from).Append(FindWord(tag, run, texts) ?? text[open..(close + 1)]);
            from = close + 1;
        }

        return filled.Append(text, from, text.Length - from).ToString();
    }

    private string? FindWord(string[] tag, PluginSavedQuestRun? run, PluginQuestTexts texts)
    {
        if (tag is not [var kind, var name] || run is null)
        {
            return null;
        }

        if (kind.Equals("Alias", StringComparison.OrdinalIgnoreCase))
        {
            var found = run.Names.FirstOrDefault(entry => Same(texts.Aliases.GetValueOrDefault(entry.Alias), name));
            if (!found.Record.IsNull)
            {
                return names.Find(found.Record);
            }

            return Same(name, "Player") ? contents.File.Header.PlayerName : null;
        }

        // The game shows a whole number without decimals and any other with two.
        return kind.Equals("Global", StringComparison.OrdinalIgnoreCase)
            ? run.Values.Where(entry => Same(names.Find(entry.RefId), name)).Select(entry =>
                entry.Value.ToString(entry.Value == MathF.Round(entry.Value) ? "F0" : "F2",
                    CultureInfo.InvariantCulture)).FirstOrDefault()
            : null;
    }

    private static bool Same(string? left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static string? Result(PluginSavedQuest quest) => quest switch
    {
        { IsFailed: true } => "failed",
        { IsCompleted: true } => "completed",
        _ => null
    };

    private static string Describe(PluginSavedObjective objective) => objective.State switch
    {
        0 => "untouched",
        1 => "shown",
        2 => "completed",
        3 => "completed, shown",
        4 => "failed",
        5 => "failed, shown",
        var other => PluginSaveReport.Text(other)
    };

    private static string[] Journal(PluginSavedQuestRun? run) => run is { JournalStage: not 0 }
        ? [PluginSaveReport.Text(run.JournalStage), PluginSaveReport.Text(run.JournalEntry)]
        : ["", ""];
}
