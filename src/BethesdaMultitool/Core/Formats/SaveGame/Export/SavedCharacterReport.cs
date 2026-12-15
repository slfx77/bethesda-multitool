using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.SaveGame.Models;

namespace BethesdaMultitool.Core.Formats.SaveGame.Export;

/// <summary>Writes the saved player part by part, with the master file's value beside the saved one.</summary>
internal static class SavedCharacterReport
{
    internal static string Generate(IReadOnlyList<SavedCharacterPart> parts, FormIdResolver? resolver)
    {
        var report = new StringBuilder("Part,Saved,MasterFile").AppendLine();
        foreach (var part in parts)
        {
            report.AppendLine(string.Join(',', part.Name, Fmt.CsvEscape(Describe(part.Kind, part.Saved, resolver)),
                Fmt.CsvEscape(Describe(part.Kind, part.Master, resolver))));
        }

        return report.ToString();
    }

    private static string Describe(SavedCharacterValue kind, object? value, FormIdResolver? resolver) =>
        (kind, value) switch
        {
            (_, null) => "",
            (SavedCharacterValue.Record, uint record) => Name(record, resolver),
            (SavedCharacterValue.Records, uint[] list) => string.Join("; ", list.Select(id => Name(id, resolver))),
            (SavedCharacterValue.Color, uint color) => NpcRecord.FormatHairColor(color) ?? "#000000 (0, 0, 0)",
            (_, float number) => number.ToString("R", CultureInfo.InvariantCulture),
            (_, float[] list) => string.Join(' ', list.Select(n => n.ToString("R", CultureInfo.InvariantCulture))),
            (_, byte[] numbers) => string.Join(' ', numbers),
            _ => value?.ToString() ?? ""
        };

    private static string Name(uint record, FormIdResolver? resolver) =>
        resolver?.GetBestNameWithRefChain(record) is { } name ? $"{name} (0x{record:X8})" : $"0x{record:X8}";
}
