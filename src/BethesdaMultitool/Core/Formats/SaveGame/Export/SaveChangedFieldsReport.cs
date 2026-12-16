using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.SaveGame.Models;

namespace BethesdaMultitool.Core.Formats.SaveGame.Export;

/// <summary>Lists every decoded field of every changed record: where it lies in the record and what it says.</summary>
internal static class SaveChangedFieldsReport
{
    internal static string Generate(SaveFile save, Dictionary<int, DecodedFormData>? decodedForms, uint[] formIdArray,
        FormIdResolver? resolver)
    {
        var report = new StringBuilder("FormID,Type,EditorID,Field,Offset,Length,Value").AppendLine();
        for (var index = 0; index < save.ChangedForms.Count; index++)
        {
            if (decodedForms?.GetValueOrDefault(index) is not { } decoded)
            {
                continue;
            }

            var form = save.ChangedForms[index];
            var formId = form.RefId.ResolveFormId(formIdArray);
            var editorId = formId != 0 && resolver != null ? resolver.ResolveCsv(formId) : "";
            var record = $"{Fmt.FId(formId)},{form.TypeName},{Fmt.CsvEscape(editorId)},";
            foreach (var field in decoded.Fields)
            {
                Append(report, record, "", field, formIdArray, resolver);
            }
        }

        return report.ToString();
    }

    /// <summary>The field's value as text: record IDs with their names, lists of numbers written out.</summary>
    internal static string Describe(DecodedField field, uint[] formIdArray, FormIdResolver? resolver) =>
        field.Value switch
        {
            SaveRefId reference => Named(field, reference, formIdArray, resolver),
            SaveCarriedItem item => Describe(item, formIdArray, resolver),
            SavedListEntry { Record: { } record } => Named(field, record, formIdArray, resolver),
            SavedActiveEffect effect => Named(field, effect.Item, formIdArray, resolver),
            _ => field.DisplayValue
        };

    /// <summary>The field's text with the record's name in place of the ID that the save stores.</summary>
    private static string Named(DecodedField field, SaveRefId reference, uint[] formIdArray, FormIdResolver? resolver) =>
        Name(reference, formIdArray, resolver) is { } name
            ? field.DisplayValue.Replace(reference.ToString(), name, StringComparison.Ordinal)
            : field.DisplayValue;

    private static string Describe(SaveCarriedItem item, uint[] formIdArray, FormIdResolver? resolver)
    {
        var text = $"{Name(item.Record, formIdArray, resolver) ?? item.Record.ToString()}, Count={item.Count}";
        if (item.Worn)
        {
            text += ", Worn";
        }

        return item.Health is { } health
            ? string.Create(CultureInfo.InvariantCulture, $"{text}, Health={health:0.##}")
            : text;
    }

    private static string? Name(SaveRefId reference, uint[] formIdArray, FormIdResolver? resolver)
    {
        var formId = reference.ResolveFormId(formIdArray);
        if (formId == 0)
        {
            return null;
        }

        return resolver?.GetBestNameWithRefChain(formId) is { } name ? $"{name} (0x{formId:X8})" : $"0x{formId:X8}";
    }

    private static void Append(StringBuilder report, string record, string parent, DecodedField field,
        uint[] formIdArray, FormIdResolver? resolver)
    {
        var path = parent + field.Name;
        var value = field.Value is float[] numbers
            ? string.Join(' ', numbers.Select(number => number.ToString("R", CultureInfo.InvariantCulture)))
            : Describe(field, formIdArray, resolver);
        report.Append(record).Append(Fmt.CsvEscape(path)).Append(',')
            .Append(CultureInfo.InvariantCulture, $"{field.DataOffset},{field.DataLength},")
            .AppendLine(Fmt.CsvEscape(value));
        foreach (var child in field.Children ?? [])
        {
            Append(report, record, path + "/", child, formIdArray, resolver);
        }
    }
}
