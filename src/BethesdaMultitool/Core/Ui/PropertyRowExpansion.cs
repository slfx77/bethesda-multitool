namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     The state of one expandable row of the record panel: expanded or not, and whether its content exists. Content
///     is built once, on the first expansion of a row that started collapsed.
/// </summary>
internal sealed class PropertyRowExpansion(bool expandedAtStart)
{
    /// <summary>The glyph of a collapsed row (U+25B6, the panel's glyph before this type existed).</summary>
    internal const string CollapsedGlyph = "▶";

    /// <summary>The glyph of an expanded row (U+25BC).</summary>
    internal const string ExpandedGlyph = "▼";

    /// <summary>Whether the row's content is shown.</summary>
    internal bool IsExpanded { get; private set; } = expandedAtStart;

    /// <summary>Whether the row's content exists: from the start for a row that starts expanded.</summary>
    internal bool IsContentBuilt { get; private set; } = expandedAtStart;

    /// <summary>The glyph the row shows for its current state.</summary>
    internal string Glyph => IsExpanded ? ExpandedGlyph : CollapsedGlyph;

    /// <summary>
    ///     Sets the state. Returns false when it was already so; <paramref name="buildContent" /> is true exactly
    ///     once, on the first expansion of a row whose content was not built.
    /// </summary>
    internal bool TrySet(bool expanded, out bool buildContent)
    {
        buildContent = false;
        if (expanded == IsExpanded)
        {
            return false;
        }

        IsExpanded = expanded;
        if (expanded && !IsContentBuilt)
        {
            IsContentBuilt = true;
            buildContent = true;
        }

        return true;
    }

    /// <summary>The row's visible text: its name, then its value when it has one.</summary>
    internal static string AccessibleName(string name, string value) =>
        string.IsNullOrWhiteSpace(value) ? name : $"{name} {value}";
}
