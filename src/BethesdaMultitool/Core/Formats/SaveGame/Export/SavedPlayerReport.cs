using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.SaveGame.Models;

namespace BethesdaMultitool.Core.Formats.SaveGame.Export;

/// <summary>Writes the tables of the saved player: one file for each kind of entry.</summary>
internal sealed class SavedPlayerReport(SavedPlayer player, uint[] formIdArray, FormIdResolver? resolver)
{
    /// <summary>Every file with the way to write it.</summary>
    internal IEnumerable<(string Name, Func<string> Render)> Files() =>
    [
        ("actor_values.csv", () => Table("Name,Permanent,Temporary,Damage", player.Values, value =>
            [value.Name, Text(value.Permanent), Text(value.Temporary), Text(value.Damage)])),
        ("inventory.csv", () => Table("FormID,Name,CountChange,Equipped,Health", player.Items, item =>
        [
            .. Record(item.Record), Text(item.Count), item.Worn ? "yes" : "",
            item.Health is { } health ? Text(health) : ""
        ])),
        ("perks.csv", () => Table("FormID,Name,Rank,From", [
            .. player.Perks.Select(perk => (Perk: perk, From: "Player")),
            .. player.CompanionPerks.Select(perk => (Perk: perk, From: "Companion"))
        ], perk => [.. Record(perk.Perk.Record), Text(perk.Perk.Number(1)), perk.From])),
        ("active_effects.csv", () => Table("FormID,Name,Effect,Magnitude,Duration,Elapsed", player.Effects, effect =>
        [
            .. Record(effect.Item), Text(effect.Effect), Text(effect.Magnitude), Text(effect.Duration),
            Text(effect.Elapsed)
        ])),
        ("notes.csv", () => Table("FormID,Name", player.Notes, note => Record(note.Record))),
        ("quest_log.csv", () => Table("FormID,Quest,Stage,Entry", player.QuestLog, entry =>
            [.. Record(entry.Record), Text(entry.Number(1)), Text(entry.Number(2))])),
        ("objectives.csv", () => Table("FormID,Quest,Objective", player.Objectives, objective =>
            [.. Record(objective.Record), Text(objective.Number(1))]))
    ];

    private static string Text(float number) => number.ToString("0.####", CultureInfo.InvariantCulture);

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    private static string Table<T>(string header, IEnumerable<T> rows, Func<T, string[]> cells)
    {
        var table = new StringBuilder(header).AppendLine();
        foreach (var row in rows)
        {
            table.AppendLine(string.Join(',', cells(row).Select(Fmt.CsvEscape)));
        }

        return table.ToString();
    }

    private string[] Record(SaveRefId? reference)
    {
        var formId = reference?.ResolveFormId(formIdArray) ?? 0;
        return formId == 0
            ? [reference?.ToString() ?? "", ""]
            : [$"0x{formId:X8}", resolver?.GetBestNameWithRefChain(formId) ?? ""];
    }
}
