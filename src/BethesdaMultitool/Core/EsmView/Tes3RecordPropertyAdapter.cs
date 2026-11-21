using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using BethesdaMultitool.Core.Formats.Tes3;

namespace BethesdaMultitool.Core.EsmView;

/// <summary>
///     The Data tab's rows for a Morrowind (TES3) record: its Morrowind view (<see cref="Tes3RecordViews" />), when
///     its type has one, followed by its decoded field tree with every reference an editor-id link, so nothing
///     stored disappears (AI packages, unknown subrecords). The tree's identity rows are left out under a view,
///     which has its own; so are its code rows when the view shows code: an INFO's view reads its result script from
///     the same BNAM its tree's "Result" leaf holds (Tes3InfoDetailReader), so the script shows once, as code (R2-1).
///     In Core so it is tested; the App's EsmBrowserTreeBuilder only calls it.
/// </summary>
internal static class Tes3RecordPropertyAdapter
{
    internal static List<EsmPropertyEntry> Convert(GenericEsmRecord record, RecordCollection records,
        FormIdResolver? resolver)
    {
        var ids = Tes3IdIndex.For(records);
        var model = Tes3RecordViews.Build(record, records);
        var rows = model is null ? new List<EsmPropertyEntry>() : RecordDetailPropertyAdapter.Convert(model);
        if (record.DecodedTree is not { Count: > 0 } tree)
        {
            return rows;
        }

        var viewShowsCode = rows.Exists(row => row.IsCode);
        foreach (var row in DecodedTreePropertyAdapter.Convert(record, tree, resolver, ids))
        {
            if (model is null || (!string.Equals(row.Category, "Identity", StringComparison.Ordinal)
                                  && !(row.IsCode && viewShowsCode)))
            {
                rows.Add(row);
            }
        }

        return rows;
    }
}
