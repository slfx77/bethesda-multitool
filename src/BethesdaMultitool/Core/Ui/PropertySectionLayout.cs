using BethesdaMultitool.Core.EsmView;

namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     One section of the record panel: its heading (null before the first heading), the list the heading folds when
///     a list row repeated the heading, and the other rows under it in their order.
/// </summary>
internal sealed record PropertySection(
    string? Title,
    EsmPropertyEntry? HeadingList,
    IReadOnlyList<EsmPropertyEntry> Rows);

/// <summary>
///     The record panel's sections in display order (ours). A section is a run of rows under one heading; a new
///     heading starts where a row's Category differs from the current one (as the panel drew them before). A list row
///     whose name repeats its section's heading becomes the heading's list, so no row repeats its heading.
/// </summary>
internal static class PropertySectionLayout
{
    /// <summary>The catalog key of a folding heading's accessible name: "{0}, {1} items".</summary>
    internal const string ListHeadingNameKey = "PropertyPanel_ListHeadingName";

    /// <summary>The catalog key of a folding heading's accessible name for a one-item list: "{0}, 1 item".</summary>
    internal const string ListHeadingNameOneKey = "PropertyPanel_ListHeadingNameOne";

    /// <summary>The catalog key that names a heading folding a list of <paramref name="count" /> items.</summary>
    internal static string HeadingNameKey(int count) => count == 1 ? ListHeadingNameOneKey : ListHeadingNameKey;

    /// <summary>The sections of a record's rows, in order.</summary>
    internal static IReadOnlyList<PropertySection> Build(IReadOnlyList<EsmPropertyEntry> properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        var sections = new List<PropertySection>();
        string? title = null;
        var rows = new List<EsmPropertyEntry>();
        foreach (var property in properties)
        {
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
