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
    ///     <paramref name="rows" />, unchanged for a record without a VMAD, a game without a layout or a record that
    ///     is not a schema record.
    /// </summary>
    internal static List<EsmPropertyEntry> AppendTo(List<EsmPropertyEntry> rows, object record,
        RecordCollection? records, FormIdResolver? resolver, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(strings);
        if (record is not GenericEsmRecord generic || records is null)
        {
            return rows;
        }

        var read = RecordScriptData.Inspect(generic, records.Game);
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
}
