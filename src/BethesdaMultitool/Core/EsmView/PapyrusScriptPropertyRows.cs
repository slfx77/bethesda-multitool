using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Subrecords.Vmad;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.EsmView;

/// <summary>
///     The records panel's Papyrus rows: appended to the rows any route built (a presentation profile, the decoded
///     tree, or the reflection route of a Starfield record that lists by name only), read from the record's stored
///     VMAD when the panel asks (VMAD-PAPYRUS design D6, D7).
/// </summary>
internal static class PapyrusScriptPropertyRows
{
    /// <summary>The generated schemas' name of the VMAD member (SkyrimSchema.g.cs and each later game's).</summary>
    internal const string RawVmadRowName = "Virtual Machine Adapter";

    /// <summary>
    ///     Appends the record's Papyrus sections to <paramref name="rows" /> and removes the decoded tree's raw
    ///     VMAD row when the read completed; a read that stopped keeps the raw row beside the "Not decoded" row.
    ///     A record whose stored bytes cannot be read here (its file is closed, or no file is behind it) gets one
    ///     stated row "Papyrus script data: not read here: ..." and keeps its raw row: never silence. Returns
    ///     <paramref name="rows" />, unchanged for a record without a VMAD, a game without a layout, or a typed
    ///     record no schema record of its FormID stands behind.
    ///     <para>
    ///         The script data is the stored VMAD of <see cref="ScriptSource" />: a schema record's own (a clone's
    ///         through its origin), and for a typed record the schema record of <paramref name="formId" />, the FormID
    ///         the tree node shows. A Skyrim load keeps typed activators, doors, furniture, lights, statics and trees
    ///         for the world viewer (RecordParser's schema bridge) and World Objects lists them, so without this a
    ///         record opened there showed no Papyrus rows while the same record opened under its signature did
    ///         (SKYRIM-RECORD-VIEWS, the look of November 20: TrapBladeSwinging01DustFX's BladeTrap).
    ///     </para>
    /// </summary>
    internal static List<EsmPropertyEntry> AppendTo(List<EsmPropertyEntry> rows, object record, uint formId,
        RecordCollection? records, FormIdResolver? resolver, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(strings);
        if (records is null || ScriptSource(record, formId, records) is not { } source)
        {
            return rows;
        }

        var (generic, read) = source;
        if (read.Status == RecordScriptStatus.NotReadable)
        {
            var (label, value) = PapyrusScriptSections.NotReadRow(strings);
            rows.Add(new EsmPropertyEntry
            {
                Name = label,
                Value = value,
                Category = PapyrusScriptSections.ScriptsTitle(strings)
            });
            return rows;
        }

        if (read.Data is not { } data)
        {
            return rows;
        }

        if (data.Status == VmadReadStatus.Complete)
        {
            rows.RemoveAll(row => row.Category == "Fields" && row.Name == RawVmadRowName);
        }

        rows.AddRange(RecordDetailPropertyAdapter.Convert(new RecordDetailModel
        {
            RecordSignature = generic.RecordType,
            FormId = generic.FormId,
            Sections = PapyrusScriptSections.Build(data, records.Game, resolver, strings)
        }));
        return rows;
    }

    /// <summary>
    ///     The record whose stored VMAD the panel reads, with its read: a schema record itself; a typed record's
    ///     schema record of the same FormID (<see cref="RecordScriptData.FindByFormId" />, as the Dialogue tab's INFO
    ///     panel finds its INFO's); none for FormID 0, a game without a layout, or a FormID no schema record holds
    ///     with a VMAD. Each panel takes one route, so a record's rows are appended once.
    /// </summary>
    private static (GenericEsmRecord Record, RecordScriptRead Read)? ScriptSource(object record, uint formId,
        RecordCollection records)
    {
        if (record is GenericEsmRecord generic)
        {
            return (generic, RecordScriptData.Inspect(generic, records.Game));
        }

        return formId == 0 ? null : RecordScriptData.FindByFormId(records.GenericRecords, formId, records.Game);
    }
}
