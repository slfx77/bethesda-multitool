using BethesdaMultitool.Core.EsmView;

namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     One section of the record panel: its heading (null before the first heading, and for the Advanced area, which
///     the panel names itself), the list the heading folds when a list row repeated the heading, and the other rows
///     under it in their order. IsAdvanced marks the one Advanced area, always the last section.
/// </summary>
internal sealed record PropertySection(
    string? Title,
    EsmPropertyEntry? HeadingList,
    IReadOnlyList<EsmPropertyEntry> Rows,
    bool IsAdvanced = false);

/// <summary>
///     The record panel's sections in display order (ours). A section is a run of rows under one heading; a new
///     heading starts where a row's Category differs from the current one (as the panel drew them before). A list row
///     whose name repeats its section's heading becomes the heading's list, so no row repeats its heading. Rows marked
///     <see cref="EsmPropertyEntry.IsAdvanced" /> leave their sections, in their order, for one last Advanced section;
///     a section they leave empty is not drawn.
/// </summary>
internal static class PropertySectionLayout
{
    /// <summary>The catalog key of a folding heading's accessible name: "{0}, {1} items".</summary>
    internal const string ListHeadingNameKey = "PropertyPanel_ListHeadingName";

    /// <summary>The catalog key of a folding heading's accessible name for a one-item list: "{0}, 1 item".</summary>
    internal const string ListHeadingNameOneKey = "PropertyPanel_ListHeadingNameOne";

    /// <summary>The catalog key that names a heading folding a list of <paramref name="count" /> items.</summary>
    internal static string HeadingNameKey(int count) => count == 1 ? ListHeadingNameOneKey : ListHeadingNameKey;

    /// <summary>
    ///     The count a list's heading or row shows: the list's stated total
    ///     (<see cref="EsmPropertyEntry.TotalCount" />)
    ///     when the record states one, else its items; 0 for a row that is no list.
    /// </summary>
    internal static int ListCount(EsmPropertyEntry row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.TotalCount ?? row.SubItems?.Count ?? 0;
    }

    /// <summary>
    ///     Whether an expandable row (not a folding heading) shows a count at its right edge: only a list whose count
    ///     the record stated (its name carried it, or a count row folded in:
    ///     <see cref="EsmPropertyEntry.TotalCount" />) and that has no value of its own. A quest stage "[10]", a struct
    ///     or a script row shows none.
    /// </summary>
    internal static bool ShowsCount(EsmPropertyEntry row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.IsExpandable && string.IsNullOrWhiteSpace(row.Value) && row.TotalCount is not null;
    }

    /// <summary>The sections of a record's rows in order, the Advanced section last when a row is advanced.</summary>
    internal static IReadOnlyList<PropertySection> Build(IReadOnlyList<EsmPropertyEntry> properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        var sections = new List<PropertySection>();
        var advanced = new List<EsmPropertyEntry>();
        string? title = null;
        var rows = new List<EsmPropertyEntry>();
        foreach (var property in properties)
        {
            if (property.IsAdvanced)
            {
                advanced.Add(property);
                continue;
            }

            if (property.Category != null && property.Category != title)
            {
                if (rows.Count > 0 || title != null)
                {
                    sections.Add(Close(title, rows));
                }

                title = property.Category;
                rows = [];
            }

            rows.Add(property);
        }

        if (rows.Count > 0 || title != null)
        {
            sections.Add(Close(title, rows));
        }

        if (advanced.Count > 0)
        {
            sections.Add(new PropertySection(null, null, advanced, true));
        }

        return sections;
    }

    /// <summary>Whether a list row repeats its section's heading (ordinal, case and outer spaces ignored).</summary>
    internal static bool RepeatsHeading(EsmPropertyEntry row, string? title)
    {
        ArgumentNullException.ThrowIfNull(row);
        return title is not null && row.IsExpandable && row.SubItems is { Count: > 0 } &&
               string.Equals(row.Name.Trim(), title.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static PropertySection Close(string? title, List<EsmPropertyEntry> rows)
    {
        var index = rows.FindIndex(row => RepeatsHeading(row, title));
        if (index < 0)
        {
            return new PropertySection(title, null, rows);
        }

        var rest = new List<EsmPropertyEntry>(rows);
        rest.RemoveAt(index);
        return new PropertySection(title, rows[index], rest);
    }
}
