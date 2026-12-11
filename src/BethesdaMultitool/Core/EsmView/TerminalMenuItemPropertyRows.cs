using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView;

/// <summary>Adapts the terminal's shared menu descriptions into structured Records rows.</summary>
internal static class TerminalMenuItemPropertyRows
{
    internal static List<EsmPropertyEntry> Create(TerminalRecord terminal, RecordCollection? records,
        FormIdResolver? resolver)
    {
        resolver ??= FormIdResolver.Empty;
        var conditions = records is null
            ? ConditionDisplayContext.ForResolver(resolver, BethesdaGame.Unknown)
            : ConditionDisplayContext.From(records, resolver);
        return TerminalRecordDetailBuilder.MenuItemSections(terminal, conditions)
            .Select(section => new EsmPropertyEntry
            {
                Name = section.Title,
                IsLineGroup = true,
                SubItems = SectionRows(section)
            })
            .ToList();
    }

    private static List<EsmPropertyEntry> SectionRows(RecordDetailSection section)
    {
        var rows = new List<EsmPropertyEntry>();
        foreach (var entry in section.Entries)
        {
            if (entry.Kind == RecordDetailEntryKind.List && entry.Items is { Count: > 0 } items)
            {
                rows.Add(new EsmPropertyEntry { Name = entry.Label, HeadingCount = items.Count });
                rows.AddRange(items.Select(item => new EsmPropertyEntry
                {
                    Name = item.Label,
                    Value = item.Value,
                    LinkedFormId = item.LinkedFormId
                }));
            }
            else if (entry.Kind == RecordDetailEntryKind.CodeBlock && entry.Value is { Length: > 0 } code)
            {
                rows.Add(new EsmPropertyEntry { Name = entry.Label });
                rows.Add(ScriptTextEntries.TextItem(code, isRecordSource: false));
            }
            else if (!string.IsNullOrEmpty(entry.Value))
            {
                rows.Add(new EsmPropertyEntry
                {
                    Name = entry.Label,
                    Value = entry.Value,
                    LinkedFormId = entry.LinkedFormId
                });
            }
        }

        return rows;
    }
}
