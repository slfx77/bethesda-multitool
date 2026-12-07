using BethesdaMultitool.Core.EsmView;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     One row of a list as the record panel pages it: <paramref name="ItemCount" /> of the list's items from
///     <paramref name="FirstItem" />. One item; two when a code block follows the item that labels it, so a block and
///     its label (the row that carries its Copy) are never on different pages and never parted by the filter.
/// </summary>
internal readonly record struct PropertyListRow(int FirstItem, int ItemCount);

/// <summary>
///     The pages and the filter of one list of the record panel (ours). The panel's grid is not virtualized, so a list
///     draws <see cref="PageSize" /> rows at a time. A list of more rows gets Previous, Next, a line that says which
///     rows of how many are shown ("101 to 200 of 1,000") and a filter box. The filter is asked of every row of the
///     list, never of the page shown alone, and its matches are paged from the first: a row matches when its name, its
///     value, one of its columns or one of its lines contains the box's text, case ignored (the Records search's
///     comparison). A list of <see cref="PageSize" /> rows or fewer is one page and gets no controls. The App's
///     PropertyListPager draws the controls and PropertyPanelBuilder the rows; nothing here needs a window.
/// </summary>
internal sealed class PropertyListPaging
{
    /// <summary>The rows of one page.</summary>
    internal const int PageSize = 100;

    /// <summary>The catalog key of the range line: "{0:N0} to {1:N0} of {2:N0}".</summary>
    internal const string RangeKey = "PropertyPanel_ListRange";

    /// <summary>The catalog key of the range line of a page of one row: "{0:N0} of {1:N0}".</summary>
    internal const string RangeOneKey = "PropertyPanel_ListRangeOne";

    /// <summary>The catalog key of the range line when no row matches the filter.</summary>
    internal const string NoMatchKey = "PropertyPanel_ListNoMatch";

    private readonly IReadOnlyList<EsmPropertyEntry> _items;
    private readonly PropertyListRow[] _rows;
    private PropertyListRow[] _matches;

    private PropertyListPaging(IReadOnlyList<EsmPropertyEntry> items, PropertyListRow[] rows)
    {
        _items = items;
        _rows = rows;
        _matches = rows;
    }

    /// <summary>The rows of the whole list, whatever the filter.</summary>
    internal int RowCount => _rows.Length;

    /// <summary>
    ///     Whether the list gets the paging controls and the filter box: it has more rows than one page holds. The
    ///     whole list decides, so the box stays when a filter leaves a page or less.
    /// </summary>
    internal bool IsPaged => _rows.Length > PageSize;

    /// <summary>The filter's text, trimmed; empty for no filter.</summary>
    internal string Filter { get; private set; } = "";

    /// <summary>The rows the filter keeps: every row when there is no filter.</summary>
    internal int MatchCount => _matches.Length;

    /// <summary>The page shown, from 0.</summary>
    internal int Page { get; private set; }

    /// <summary>The pages of the rows the filter keeps: 1 when it keeps none.</summary>
    internal int PageCount => Math.Max(1, (_matches.Length + PageSize - 1) / PageSize);

    /// <summary>Whether a page comes before the one shown.</summary>
    internal bool CanGoPrevious => Page > 0;

    /// <summary>Whether a page comes after the one shown.</summary>
    internal bool CanGoNext => Page + 1 < PageCount;

    /// <summary>The number, from 1, of the first row shown among the rows the filter keeps; 0 when none.</summary>
    internal int First => _matches.Length == 0 ? 0 : (Page * PageSize) + 1;

    /// <summary>The number of the last row shown among the rows the filter keeps; 0 when it keeps none.</summary>
    internal int Last => Math.Min(_matches.Length, (Page + 1) * PageSize);

    /// <summary>The rows of the page shown, in the list's order.</summary>
    internal IReadOnlyList<PropertyListRow> PageRows =>
        new ArraySegment<PropertyListRow>(_matches, Page * PageSize, Last - (Page * PageSize));

    /// <summary>
    ///     The paging of a list's items, on its first page with no filter. A code block (<see cref="IsCodeBlock" />)
    ///     joins the row of the item before it, the row that labels it (CodeBlockPlan.LabelIndex); a block that follows
    ///     another block, or opens the list, is a row of its own.
    /// </summary>
    internal static PropertyListPaging For(IReadOnlyList<EsmPropertyEntry> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var rows = new List<PropertyListRow>(items.Count);
        for (var index = 0; index < items.Count; index++)
        {
            var labelsBlock = index + 1 < items.Count && !IsCodeBlock(items[index]) && IsCodeBlock(items[index + 1]);
            rows.Add(new PropertyListRow(index, labelsBlock ? 2 : 1));
            if (labelsBlock)
            {
                index++;
            }
        }

        return new PropertyListPaging(items, [.. rows]);
    }

    /// <summary>
    ///     A list item the panel draws as a code block: a value only (no name, link or columns) that its producer
    ///     marked as code and that is not empty.
    /// </summary>
    internal static bool IsCodeBlock(EsmPropertyEntry item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item is { Col1: null, Col2: null, Col3: null, Col4: null, LinkedFormId: null }
               && string.IsNullOrEmpty(item.Name) && CodeBlockPlan.IsCodeValue(item.IsCode, item.Value);
    }

    /// <summary>
    ///     Sets the filter to <paramref name="text" />, outer spaces ignored (null, empty or spaces: no filter), asks
    ///     it of every row of the list and shows the first page of what it keeps. Returns false, changing nothing,
    ///     when the filter is the one already set.
    /// </summary>
    internal bool SetFilter(string? text)
    {
        var filter = text?.Trim() ?? "";
        if (string.Equals(filter, Filter, StringComparison.Ordinal))
        {
            return false;
        }

        Filter = filter;
        _matches = filter.Length == 0 ? _rows : Array.FindAll(_rows, row => Matches(row, filter));
        Page = 0;
        return true;
    }

    /// <summary>Shows the page before. Returns false, changing nothing, on the first page.</summary>
    internal bool GoPrevious()
    {
        if (!CanGoPrevious)
        {
            return false;
        }

        Page--;
        return true;
    }

    /// <summary>Shows the page after. Returns false, changing nothing, on the last page.</summary>
    internal bool GoNext()
    {
        if (!CanGoNext)
        {
            return false;
        }

        Page++;
        return true;
    }

    /// <summary>
    ///     The line beside Previous and Next, in the display language and its number format: "101 to 200 of 1,000"
    ///     (the rows shown of the rows the filter keeps), "101 of 101" for a page of one row, and the no-match words
    ///     when the filter keeps none.
    /// </summary>
    internal string RangeText(IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        if (_matches.Length == 0)
        {
            return strings.GetString(NoMatchKey);
        }

        return First == Last
            ? strings.Format(RangeOneKey, First, _matches.Length)
            : strings.Format(RangeKey, First, Last, _matches.Length);
    }

    private bool Matches(PropertyListRow row, string filter)
    {
        for (var index = row.FirstItem; index < row.FirstItem + row.ItemCount; index++)
        {
            if (ItemMatches(_items[index], filter))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>An item's texts, and for an item of several lines (IsLineGroup) each line's name and value.</summary>
    private static bool ItemMatches(EsmPropertyEntry item, string filter)
    {
        if (Holds(item.Name, filter) || Holds(item.Value, filter) || Holds(item.Col1, filter) ||
            Holds(item.Col2, filter) || Holds(item.Col3, filter) || Holds(item.Col4, filter))
        {
            return true;
        }

        return item is { IsLineGroup: true, SubItems: { } lines } &&
               lines.Exists(line => Holds(line.Name, filter) || Holds(line.Value, filter));
    }

    private static bool Holds(string? text, string filter) =>
        text?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true;
}
