using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Show;

/// <summary>
///     Shows Morrowind (TES3) records through their Morrowind views (<see cref="Tes3RecordViews" />). First in the
///     renderer chain: one id can name an NPC and a topic at once (198 in Morrowind.esm), so every record the id
///     names is shown, one panel each, the last loaded definition of each type. The curated view only; the Data
///     tab adds the decoded field tree.
/// </summary>
internal sealed class Tes3RecordShowRenderer : IRecordDisplayRenderer
{
    public bool TryShow(RecordCollection records, FormIdResolver resolver, uint? formId, string? editorId,
        ShowRenderContext context)
    {
        if (!records.IsTes3)
        {
            return false;
        }

        var matches = records.GenericRecords
            .Where(r => r.Tes3 is not null &&
                        ((formId.HasValue && r.FormId == formId.Value) ||
                         (!string.IsNullOrEmpty(editorId) &&
                          string.Equals(r.EditorId, editorId, StringComparison.OrdinalIgnoreCase))))
            .GroupBy(r => r.RecordType, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => group.MaxBy(r => r.FormId)!)
            .ToList();

        var shown = new List<(GenericEsmRecord Record, RecordDetailModel Model)>();
        foreach (var record in matches)
        {
            if (Tes3RecordViews.Build(record, records) is { } model)
            {
                shown.Add((record, model));
            }
        }

        if (shown.Count == 0)
        {
            return false;
        }

        if (matches.Count > 1)
        {
            context.Console.WriteLine(
                $"{matches.Count} records are named \"{editorId}\": " +
                string.Join(", ", matches.Select(record => record.RecordType)));
        }

        foreach (var (_, model) in shown)
        {
            SharedRecordDetailShowRenderer.Render(context.Console, model, context.FullText);
        }

        // A record the id also names but without a Morrowind view is named, never silently left out.
        foreach (var record in matches.Where(record => !shown.Exists(item => ReferenceEquals(item.Record, record))))
        {
            context.Console.WriteLine(
                $"Also {record.RecordType} 0x{record.FormId:X8} {record.EditorId}: show it by its FormID.");
        }

        return true;
    }
}
