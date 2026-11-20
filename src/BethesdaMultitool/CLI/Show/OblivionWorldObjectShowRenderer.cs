using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;

namespace BethesdaMultitool.CLI.Show;

/// <summary>
///     `show` for an Oblivion activator, door, furniture, light, static or tree: Oblivion's own fields
///     (<see cref="OblivionWorldObjectFields" />, OB-WORLDOBJ-SHOW), rendered as the shared detail panel. It sits just
///     before the typed world-object renderers (Door, Light, Furniture, Activator, Static), which print New Vegas's
///     rows from the typed records an Oblivion load keeps for the world viewer; for every other game, type or record,
///     and for a record whose stored subrecords cannot be read, it declines and they render as before.
/// </summary>
/// <param name="readSubrecords">The stored subrecords of a record; null reads them from the record's file.</param>
internal sealed class OblivionWorldObjectShowRenderer(
    Func<GenericEsmRecord, IReadOnlyList<RawSubrecord>?>? readSubrecords = null) : IRecordDisplayRenderer
{
    public bool TryShow(RecordCollection records, FormIdResolver resolver, uint? formId, string? editorId,
        ShowRenderContext context)
    {
        if (!OblivionWorldObjectFields.TryBuildForLookup(records, resolver, formId, editorId, out var model,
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
