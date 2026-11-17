using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Subrecords.Vmad;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Show;

/// <summary>
///     <c>show</c>'s second panel: after a renderer showed the record, its Papyrus script data, titled "Papyrus script
///     data". Only for a game with a VMAD layout (Skyrim, Fallout 4, Fallout 76, Starfield) and a record that carries
///     a VMAD: every other <c>show</c> prints exactly what it printed before (the method returns before reading
///     anything). A record whose stored bytes cannot be read here (<c>show --load-order</c>, whose plugin loads are
///     closed before it renders) gets one stated line instead of the panel, never silence.
/// </summary>
internal static class PapyrusScriptShowRenderer
{
    /// <summary>Writes the panel, or the stated line, when the looked-up record's game has VMAD.</summary>
    internal static void RenderAfter(RecordCollection records, FormIdResolver resolver, uint? formId,
        string? editorId, ShowRenderContext context)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(context);
        if (VmadLayout.For(records.Game) is null)
        {
            return;
        }

        (GenericEsmRecord Record, RecordScriptRead Read)? found = null;
        if (formId is { } id)
        {
            found = RecordScriptData.FindByFormId(records.GenericRecords, id, records.Game);
        }
        else if (!string.IsNullOrEmpty(editorId))
        {
            found = RecordScriptData.Find(records.GenericRecords,
                record => string.Equals(record.EditorId, editorId, StringComparison.OrdinalIgnoreCase),
                records.Game);
        }

        if (found is not { } script)
        {
            return;
        }

        if (script.Read.Data is { } data)
        {
            var model = PapyrusScriptSections.Model(script.Record, data, records.Game, resolver, CliText.Catalog);
            SharedRecordDetailShowRenderer.Render(context.Console, model, context.FullText);
            return;
        }

        var (label, value) = PapyrusScriptSections.NotReadRow(CliText.Catalog);
        context.Console.WriteLine();
        context.Console.MarkupLine($"[cyan]{Markup.Escape(label)}:[/] {Markup.Escape(value)}");
    }
}
