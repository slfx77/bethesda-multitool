namespace BethesdaMultitool.Core.Layouts;

/// <summary>
///     The page a layout shows and the pages its Previous and Next buttons may reach. A cursor is always on a page of
///     its document, or on page zero of a document without pages.
/// </summary>
/// <param name="Page">The page shown, from zero.</param>
/// <param name="PageCount">The document's page count.</param>
internal readonly record struct LayoutPageCursor(int Page, int PageCount)
{
    /// <summary>The page number as the tab writes it, from one.</summary>
    internal int Number => Page + 1;

    /// <summary>Whether a page comes before this one.</summary>
    internal bool CanGoPrevious => PageCount > 0 && Page > 0;

    /// <summary>Whether a page comes after this one.</summary>
    internal bool CanGoNext => Page + 1 < PageCount;

    /// <summary>
    ///     The cursor for a requested page of a document: the page itself when the document has it, else the nearest
    ///     page (a history entry made on page 12 restores on the last page of a document that now has 9).
    /// </summary>
    /// <param name="requested">The page asked for.</param>
    /// <param name="pageCount">The document's page count.</param>
    /// <returns>The cursor.</returns>
    internal static LayoutPageCursor At(int requested, int pageCount)
    {
        var count = Math.Max(pageCount, 0);
        return new LayoutPageCursor(count == 0 ? 0 : Math.Clamp(requested, 0, count - 1), count);
    }

    /// <summary>The cursor <paramref name="step" /> pages away, or null when the document has no such page.</summary>
    /// <param name="step">Pages to move: -1 for Previous, 1 for Next.</param>
    /// <returns>The moved cursor, or null.</returns>
    internal LayoutPageCursor? Step(int step)
    {
        var page = (long)Page + step;
        return page >= 0 && page < PageCount ? this with { Page = (int)page } : null;
    }
}
