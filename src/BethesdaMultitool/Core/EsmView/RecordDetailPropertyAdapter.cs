using BethesdaMultitool.Core.Formats.Esm.Presentation;

namespace BethesdaMultitool.Core.EsmView;

/// <summary>
///     Flattens a Core <see cref="RecordDetailModel" /> into the GUI's <see cref="EsmPropertyEntry" /> rows, through
///     the panel's own rules (<see cref="PanelRowRules" />). The GUI's adapter only: CLI <c>show</c> renders the model
///     itself and never reads these rows.
/// </summary>
internal static class RecordDetailPropertyAdapter
{
    /// <summary>
    ///     Converts a record-detail model's sections and entries into a flat property-entry list, in the model's
    ///     order, then applies the record panel's rules (coded values by their meaning, developer facts marked for
    ///     the Advanced area, links labeled by their target's name, one count per list).
    /// </summary>
    internal static List<EsmPropertyEntry> Convert(RecordDetailModel model)
    {
        var properties = new List<EsmPropertyEntry>();

        foreach (var section in model.Sections)
        {
            foreach (var entry in section.Entries)
            {
                switch (entry.Kind)
                {
                    case RecordDetailEntryKind.List:
                        properties.Add(new EsmPropertyEntry
                        {
                            Name = entry.Label,
                            Value = "",
                            Category = section.Title,
                            IsExpandable = true,
                            IsExpandedByDefault = entry.ExpandByDefault,
                            SubItems = entry.Items?.Select(ConvertItem).ToList()
                        });
                        break;

                    default:
                        // A code block stays fixed-width (IsCode); a coded value carries its producer's mark, and a
                        // developer fact its producer marked goes to the Advanced area (IsAdvanced); a row that opens
                        // the Dialogue tab stays that row (OpensInDialogue).
                        properties.Add(new EsmPropertyEntry
                        {
                            Name = entry.Label,
                            Value = entry.Value ?? "",
                            Category = section.Title,
                            LinkedFormId = entry.LinkedFormId,
                            CodeMeaning = entry.CodeMeaning,
                            CodeText = entry.CodeText,
                            IsCode = entry.Kind == RecordDetailEntryKind.CodeBlock,
                            IsAdvanced = entry.IsAdvanced,
                            OpensInDialogue = entry.OpensInDialogue
                        });
                        break;
                }
            }
        }

        return PanelRowRules.Apply(properties);
    }

    private static EsmPropertyEntry ConvertItem(RecordDetailListItem item)
    {
        var expandable = item.ExpansionItems is { Count: > 0 };
        return new EsmPropertyEntry
        {
            Name = item.Label,
            Value = expandable ? string.Empty : item.Value,
            HeadingCount = item.HeadingCount,
            LinkedFormId = item.LinkedFormId,
            ScriptLink = item.ScriptLink,
            IsCode = item.IsCode,
            IsExpandable = expandable,
            SubItems = item.ExpansionItems?.Select(ConvertItem).ToList()
        };
    }
}
