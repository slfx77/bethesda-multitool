using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Ui;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Records;

namespace BethesdaMultitool.Core.EsmView;

/// <summary>What a record's panel rows need from their window to become Shared's record fields.</summary>
internal sealed class RecordPanelContext
{
    /// <summary>The display catalog of the panel's own texts (the Source heading and the Dialogue and Assets links).</summary>
    internal required IStringCatalog Words { get; init; }

    /// <summary>Whether a FormID can be opened: a record of the tree, a dialogue record or a FormID map entry.</summary>
    internal required Func<uint, bool> IsNavigable { get; init; }

    /// <summary>The kind of file a field names, from its label and its value, or null when it names none.</summary>
    internal required Func<string, string, AssetNodeKind?> AssetKind { get; init; }

    /// <summary>Whether the record's bytes can be shown in its file (the Source section's offset link).</summary>
    internal bool ShowsOffset { get; init; }

    /// <summary>Whether the record is a music type (MUSC), whose file fields the engine reads under Data\Music\.</summary>
    internal bool MusicRecord { get; init; }

    /// <summary>Whether a list starts open; null keeps the row's own <see cref="EsmPropertyEntry.IsExpandedByDefault" />.</summary>
    internal Func<EsmPropertyEntry, bool>? OpensAtStart { get; init; }
}

/// <summary>
///     A record's panel sections (<see cref="PropertySectionLayout" />) as Shared's record view draws them, row for row as
///     PropertyPanelBuilder drew them: the same texts, links, lists, code and colors, the rules taken in its order.
/// </summary>
/// <remarks>
///     Top-level rows and list items follow different rules, as the panel's did: a top-level FormID row links its value,
///     a list item its name; only list items are tables; only a line group's lines link their values. A link is a
///     <see cref="RecordFormLink" /> and the other targets of <c>RecordLinkTargets.cs</c>, a Papyrus row its
///     <see cref="Formats.Papyrus.PapyrusScriptLink" />, all opened by the window.
/// </remarks>
internal static class RecordSectionsAdapter
{
    /// <summary>The sections of a record's panel rows, the Source section last.</summary>
    /// <param name="sections">The rows grouped as the panel groups them.</param>
    /// <param name="context">The window's texts, links and files.</param>
    /// <returns>The sections Shared's record view draws.</returns>
    internal static IReadOnlyList<RecordSection> Convert(IReadOnlyList<PropertySection> sections, RecordPanelContext context)
    {
        ArgumentNullException.ThrowIfNull(sections);
        ArgumentNullException.ThrowIfNull(context);
        var result = new List<RecordSection>(sections.Count + 1);
        var hasSource = false;
        foreach (var section in sections)
        {
            if (section.IsAdvanced)
            {
                result.Add(Source(section.Rows, context));
                hasSource = true;
                continue;
            }

            var fields = new List<RecordField>();
            int? count = null;
            var folded = false;
            if (section.HeadingList is { } list)
            {
                // The heading folds its list: the section holds the list's items first, then its other rows, and
                // starts folded as the list did, unless other rows would fold with it.
                fields.AddRange(Items(list.SubItems ?? [], list, context));
                count = PropertySectionLayout.ListCount(list);
                folded = section.Rows.Count == 0 && !Opens(list, context);
            }

            foreach (var row in section.Rows)
            {
                fields.Add(Top(row, context));
            }

            result.Add(new RecordSection(section.Title ?? "", fields) { Count = count, IsFoldedByDefault = folded });
        }

        if (!hasSource && context.ShowsOffset)
        {
            result.Add(Source([], context));
        }

        return result;
    }

    /// <summary>The Source section: each advanced row as its name and stored value, then the offset link.</summary>
    private static RecordSection Source(IReadOnlyList<EsmPropertyEntry> rows, RecordPanelContext context)
    {
        var fields = new List<RecordField>(rows.Count + 1);
        foreach (var row in rows)
        {
            fields.Add(Asset(row.Name, row.Name, row.Value, context) ?? new RecordField(row.Name, row.Value));
        }

        if (context.ShowsOffset)
        {
            fields.Add(new RecordField("", context.Words.GetString("Button_GoToOffset.Content"))
            {
                LinkTarget = RecordOffsetLink.Instance
            });
        }

        return new RecordSection(context.Words.GetString("Records_Source"), fields);
    }

    /// <summary>A section's own row (AddExpandableRow, then AddSimpleRow's order).</summary>
    private static RecordField Top(EsmPropertyEntry row, RecordPanelContext context)
    {
        if (row is { IsExpandable: true, SubItems.Count: > 0 })
        {
            return Expandable(row, context);
        }

        if (row is { OpensInDialogue: true, LinkedFormId: { } topic })
        {
            return DialogueLink(row, topic, context);
        }

        if (Navigable(row.LinkedFormId, context) is { } link)
        {
            return new RecordField(row.Name, row.Value) { LinkTarget = link, LinkToolTip = row.LinkTooltip };
        }

        if (row.IsCode && row.Value.Length > 0)
        {
            return new RecordField(row.Name, row.Value) { IsCode = true, IsExpandedByDefault = true };
        }

        // A link that cannot be followed shows the text it stored ("Name (Editor ID: X) [0x...]").
        return Asset(row.Name, row.Name, row.Value, context) ?? new RecordField(row.Name, PanelRowRules.UnlinkedText(row));
    }

    /// <summary>A row that opens to its items: its count at the right when the record states one, else its summary.</summary>
    private static RecordField Expandable(EsmPropertyEntry row, RecordPanelContext context)
    {
        var items = row.SubItems!;
        var open = Opens(row, context);

        // A row whose one item is its code is that code, named by the row, so Copy says the row's name as it did.
        if (items.Count == 1 && PropertyListPaging.IsCodeBlock(items[0]))
        {
            return new RecordField(row.Name, items[0].Value) { IsCode = true, IsExpandedByDefault = open };
        }

        var counted = PropertySectionLayout.ShowsCount(row);
        return new RecordField(row.Name, counted ? "" : row.Value)
        {
            Children = Items(items, row, context),
            IsExpandedByDefault = open,
            Count = counted ? row.TotalCount : null
        };
    }

    /// <summary>The items of a list (AddListRow's order).</summary>
    private static List<RecordField> Items(List<EsmPropertyEntry> items, EsmPropertyEntry parent,
        RecordPanelContext context)
    {
        var fields = new List<RecordField>(items.Count);
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            if (item is { IsExpandable: true, SubItems.Count: > 0 })
            {
                fields.Add(Expandable(item, context));
            }
            else if (item.HeadingCount is { } heading)
            {
                fields.Add(new RecordField(item.Name, "") { IsHeading = true, Count = heading });
            }
            else if (PropertyListPaging.IsCodeBlock(item))
            {
                fields.Add(Code("", item.Value));
            }
            else if (item is { IsLineGroup: true, SubItems.Count: > 0 })
            {
                AddLineGroup(fields, item, context);
            }
            else if (item.Col1 is not null || item.Col2 is not null || item.Col3 is not null || item.Col4 is not null)
            {
                fields.Add(Table(item, context));
            }
            else if (item.Name.Length == 0 && item.LinkedFormId is null)
            {
                // A value alone; a file it names is labeled by the list's name.
                fields.Add(Asset("", parent.Name, item.Value, context) ?? new RecordField("", item.Value));
            }
            else if (item.ScriptLink is { } script)
            {
                fields.Add(new RecordField("", item.Name) { LinkTarget = script });
            }
            else if (Navigable(item.LinkedFormId, context) is { } link)
            {
                fields.Add(NamedLink(item, link));
            }
            else if (index + 1 < items.Count && PropertyListPaging.IsCodeBlock(items[index + 1]))
            {
                // A code item's label and the code are one row: Copy and the block are named by the label.
                fields.Add(Code(item.Name, items[++index].Value));
            }
            else
            {
                fields.Add(NameValue(item, context));
            }
        }

        return fields;
    }

    /// <summary>A line group's lines in the list itself (so the list's filter finds them), under its name.</summary>
    private static void AddLineGroup(List<RecordField> fields, EsmPropertyEntry group, RecordPanelContext context)
    {
        if (group.Name.Length > 0)
        {
            fields.Add(new RecordField(group.Name, "") { IsHeading = true });
        }

        var lines = group.SubItems!;
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            if (PropertyListPaging.IsCodeBlock(line))
            {
                fields.Add(Code("", line.Value));
            }
            else if (line.HeadingCount is { } count)
            {
                fields.Add(new RecordField(line.Name, "") { IsHeading = true, Count = count });
            }
            else if (index + 1 < lines.Count && PropertyListPaging.IsCodeBlock(lines[index + 1]))
            {
                fields.Add(Code(line.Name, lines[++index].Value));
            }
            else
            {
                fields.Add(NameValue(line, context));
            }
        }
    }

    /// <summary>A list item of columns: each column's link where the panel drew one, column 0's as the row's link.</summary>
    private static RecordField Table(EsmPropertyEntry item, RecordPanelContext context)
    {
        string?[] columns = [item.Col1, item.Col2, item.Col3, item.Col4];
        var last = Array.FindLastIndex(columns, column => column is not null);
        object?[] links =
        [
            null,
            AssetTarget(item.Name, item.Col2, context),
            (object?)Navigable(item.Col3FormId, context) ?? AssetTarget(item.Name, item.Col3, context),
            Col4Link(item, context)
        ];
        return new RecordField(item.Name, item.Value)
        {
            Cells = [.. columns.Take(last + 1).Select(column => column ?? "")],
            LinkTarget = Col1Link(item, context),
            CellLinks = [.. links.Take(last + 1)]
        };
    }

    /// <summary>Column 0: the cell in the World map, else the record, else a file.</summary>
    private static object? Col1Link(EsmPropertyEntry item, RecordPanelContext context)
    {
        if (item.CellNavigationFormId is > 0 and var cell)
        {
            return new RecordCellLink(cell);
        }

        return (object?)Navigable(item.LinkedFormId, context) ?? AssetTarget(item.Name, item.Col1, context);
    }

    /// <summary>Column 3: the cell in the World map, else the record, else a file.</summary>
    private static object? Col4Link(EsmPropertyEntry item, RecordPanelContext context)
    {
        if (item.Col4CellNavigationFormId is > 0 and var cell)
        {
            return new RecordCellLink(cell);
        }

        return (object?)Navigable(item.Col4FormId, context) ?? AssetTarget(item.Name, item.Col4, context);
    }

    /// <summary>A list item whose name is the link, with its value beside it when the value says something more.</summary>
    private static RecordField NamedLink(EsmPropertyEntry item, RecordFormLink link)
    {
        if (LinkedSubItemValueRule.ShowsValue(item.Name, item.Value, link.FormId))
        {
            return new RecordField(item.Name, item.Value) { LinkTarget = link, IsNameLink = true };
        }

        return new RecordField("", item.Name.Length > 0 ? item.Name : item.Value) { LinkTarget = link };
    }

    /// <summary>A name and its value: a record link, a color, a file, or text (AddNameValueSubItem).</summary>
    private static RecordField NameValue(EsmPropertyEntry item, RecordPanelContext context)
    {
        if (Navigable(item.LinkedFormId, context) is { } link)
        {
            return new RecordField(item.Name, item.Value) { LinkTarget = link, LinkToolTip = item.LinkTooltip };
        }

        if (item.Swatch is { } swatch)
        {
            return new RecordField(item.Name, item.Value) { Color = (swatch.R << 16) | (swatch.G << 8) | swatch.B };
        }

        return Asset(item.Name, item.Name, item.Value, context) ?? new RecordField(item.Name, item.Value);
    }

    /// <summary>The "Open in the Dialogue tab" row, with the number of lines when the record states it.</summary>
    private static RecordField DialogueLink(EsmPropertyEntry row, uint topic, RecordPanelContext context)
    {
        var text = row.TotalCount is { } total
            ? context.Words.Format("Records_OpenInDialogue", total.ToString("N0", context.Words.Culture))
            : context.Words.GetString("Quest_OpenInDialogue");
        return new RecordField("", text) { LinkTarget = new RecordDialogueLink(topic) };
    }

    /// <summary>A file a field names, as a link to the Assets pane; a picture or a sound opens under the row.</summary>
    private static RecordField? Asset(string name, string label, string value, RecordPanelContext context)
    {
        if (AssetTarget(label, value, context) is not { } target)
        {
            return null;
        }

        return new RecordField(name, value)
        {
            LinkTarget = target,
            LinkToolTip = context.Words.GetString("Records_OpenAsset"),
            HasDetail = target.Kind is AssetNodeKind.Texture or AssetNodeKind.Sprite or AssetNodeKind.Audio
        };
    }

    private static RecordAssetLink? AssetTarget(string label, string? value, RecordPanelContext context) =>
        string.IsNullOrEmpty(value) || context.AssetKind(label, value) is not { } kind ? null : new RecordAssetLink(label, value, kind, context.MusicRecord);

    private static RecordFormLink? Navigable(uint? formId, RecordPanelContext context) =>
        formId is > 0 and var id && context.IsNavigable(id) ? new RecordFormLink(id) : null;

    private static RecordField Code(string name, string code) => new(name, code) { IsCode = true, IsExpandedByDefault = true };

    private static bool Opens(EsmPropertyEntry row, RecordPanelContext context) =>
        context.OpensAtStart?.Invoke(row) ?? row.IsExpandedByDefault;
}
