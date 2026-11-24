using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;

namespace BethesdaMultitool.CLI.Show;

/// <summary>
///     `show` for an Oblivion script: Oblivion's own SCPT fields (<see cref="OblivionScriptFields" />,
///     RECORDS-POLISH-1), rendered as the shared detail panel, the same model the Records panel shows. It sits just
///     before the typed <see cref="ScriptShowRenderer" />, which prints New Vegas's rows ("Compiled flag") from the
///     typed record an Oblivion load keeps; for every other game, type or record, and for a record whose stored
///     subrecords cannot be read, it declines and that renderer takes it as before.
/// </summary>
/// <param name="readSubrecords">The stored subrecords of a record; null reads them from the record's file.</param>
internal sealed class OblivionScriptShowRenderer(
    Func<GenericEsmRecord, IReadOnlyList<RawSubrecord>?>? readSubrecords = null) : IRecordDisplayRenderer
{
    public bool TryShow(RecordCollection records, FormIdResolver resolver, uint? formId, string? editorId,
        ShowRenderContext context)
    {
        if (!OblivionScriptFields.TryBuildForLookup(records, resolver, formId, editorId, out var model,
                readSubrecords) ||
            model == null)
        {
            return false;
        }

        SharedRecordDetailShowRenderer.Render(context.Console,
            RecordDetailNestedPayloads.Append(model, records, resolver), context.FullText);
        return true;
    }
}
