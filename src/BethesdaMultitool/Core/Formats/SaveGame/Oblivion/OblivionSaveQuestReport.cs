using System.Globalization;
using System.Text;
using static BethesdaMultitool.Core.Formats.SaveGame.Plugin.PluginSaveReport;

namespace BethesdaMultitool.Core.Formats.SaveGame.Oblivion;

/// <summary>
///     Writes the quests of an Oblivion save: a table of them, the journal's entries in the order they were written,
///     and, with the texts of a plugin, the journal itself.
/// </summary>
internal sealed class OblivionSaveQuestReport(OblivionSaveContents contents, OblivionSaveNames names,
    IReadOnlyList<OblivionJournalEntry> journal)
{
    private readonly Dictionary<uint, OblivionSavedQuest> _quests = contents.Changes
        .Where(change => change.Type == OblivionChange.Quest).DistinctBy(change => change.FormId)
        .ToDictionary(change => change.FormId, change => OblivionSavedQuest.Read(contents.Open(change), change.Flags));

    public void AddTo(Dictionary<string, string> reports)
    {
        reports["quests.csv"] = Table("FormID,Plugin,Name,State,StagesDone", _quests, row =>
        [
            .. OblivionSaveReport.Record(contents, names, row.Key), row.Value.State,
            string.Join(' ', row.Value.Stages.Where(stage => stage.IsDone).Select(stage => stage.Index))
        ]);
        reports["quest_log.csv"] = Table("FormID,Plugin,Name,Stage,Entry,Date,Text", journal, entry =>
        [
            .. OblivionSaveReport.Record(contents, names, entry.Quest), Text(entry.Stage), Text(entry.Entry),
            FindDate(entry), FindText(entry)
        ]);
        var words = new StringBuilder();
        foreach (var (entry, text) in journal.Select(entry => (entry, FindText(entry))).Where(row => row.Item2 is not null))
        {
            words.AppendLine(CultureInfo.InvariantCulture, $"{FindDate(entry)}: {names.Find(entry.Quest)}").AppendLine()
                .AppendLine(text).AppendLine();
        }

        if (words.Length > 0)
        {
            reports["journal.txt"] = words.ToString();
        }
    }

    /// <summary>The entry's text. A plugin that has another stage at its place is not the one the save was made with.</summary>
    private string? FindText(OblivionJournalEntry entry) =>
        names.FindQuest(entry.Quest)?.Entries is { } entries && entry.Entry < entries.Count &&
        entries[entry.Entry] is var (stage, text) && stage == entry.Stage
            ? text
            : null;

    /// <summary>The quest's stage holds the day on which each of its texts was written.</summary>
    private string? FindDate(OblivionJournalEntry entry)
    {
        foreach (var (index, day, year) in _quests.GetValueOrDefault(entry.Quest)?.Stages
                     .FirstOrDefault(stage => stage.Index == entry.Stage)?.Entries ?? [])
        {
            if (index == entry.Entry && year != 0)
            {
                return OblivionCalendar.Describe(year, day);
            }
        }

        return null;
    }
}
