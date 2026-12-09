using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.SaveGame.Export;

internal static class ClassicSaveReport
{
    internal static string Summary(ClassicSaveDetails save, Func<string, string>? localize = null)
    {
        var title = save.Game switch
        {
            BethesdaGame.Fallout1 => "Fallout",
            BethesdaGame.Fallout2 => "Fallout 2",
            BethesdaGame.FalloutTactics => "Fallout Tactics",
            BethesdaGame.Fallout4 => "Fallout 4",
            _ => save.Game.ToString()
        };
        var text = new StringBuilder().AppendLine(title).AppendLine(save.SourcePath);
        foreach (var section in save.Fields.GroupBy(field => field.Section))
        {
            text.AppendLine().AppendLine(localize is null ? section.Key : ClassicSaveDetails.DisplayLabel(section.Key, localize));
            foreach (var field in section)
            {
                var name = localize is null ? field.Name : ClassicSaveDetails.DisplayFieldName(field, localize);
                text.Append(name).Append(": ").AppendLine(field.Value);
            }
        }

        return text.ToString();
    }

    internal static Dictionary<string, string> Generate(ClassicSaveDetails save)
    {
        var csv = new StringBuilder().AppendLine("Section,Field,Value");
        foreach (var field in save.Fields)
        {
            csv.Append(Fmt.CsvEscape(field.Section)).Append(',')
                .Append(Fmt.CsvEscape(field.Name)).Append(',')
                .AppendLine(Fmt.CsvEscape(field.Value));
        }

        return new Dictionary<string, string>
        {
            ["save_summary.txt"] = Summary(save),
            ["save_fields.csv"] = csv.ToString()
        };
    }
}
