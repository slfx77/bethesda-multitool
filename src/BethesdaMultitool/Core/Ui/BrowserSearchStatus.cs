using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Ui;

/// <summary>Which browser tree a search belongs to: what its matches are called.</summary>
internal enum BrowserSearchKind
{
    /// <summary>The Records tab's record tree: its matches are records.</summary>
    Records,

    /// <summary>The Dialogue tab's quest and topic tree: its matches are topics.</summary>
    Topics
}

/// <summary>
///     What a browser tree shows for its search: the status line under the search box, or the message in the tree's
///     own area when nothing matches. Either is null when it is not shown; both are null when the box is empty, so the
///     status line collapses.
/// </summary>
/// <param name="UnderBox">The status under the search box ("2 records match "latest rumors""), or null.</param>
/// <param name="InTree">The nothing-found message drawn where the tree's rows would be, or null.</param>
internal sealed record BrowserSearchStatusText(string? UnderBox, string? InTree);

/// <summary>
///     The words of a browser tree's search, recomputed from the query and its result every time the tree is rebuilt
///     and never written to the window's status line. A search that matched nothing says so in the tree's area with
///     what to try next; a search that matched says how many under its own box; a search the tree stopped at its
///     limit (the Records tab shows at most 200 matches) says that the first ones are shown, never a total it did not
///     count.
/// </summary>
internal static class BrowserSearchStatus
{
    /// <summary>The status of one search.</summary>
    /// <param name="query">The search box's text; blank means no search.</param>
    /// <param name="matches">The matches the tree shows.</param>
    /// <param name="shownLimit">
    ///     The most matches the Records tree shows, or null when it shows them all; the Dialogue tree has no limit, so
    ///     a limit given with <see cref="BrowserSearchKind.Topics" /> is ignored.
    /// </param>
    /// <param name="kind">Which tree searched.</param>
    /// <param name="strings">The display language.</param>
    /// <returns>The texts to show.</returns>
    public static BrowserSearchStatusText For(string? query, int matches, int? shownLimit, BrowserSearchKind kind,
        IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        if (string.IsNullOrWhiteSpace(query))
        {
            return new BrowserSearchStatusText(null, null);
        }

        var shown = query.Trim();
        var records = kind == BrowserSearchKind.Records;
        if (matches <= 0)
        {
            return new BrowserSearchStatusText(null,
                strings.Format(records ? "Records_SearchNone" : "Dialogue_SearchNone", shown));
        }

        if (records && shownLimit is { } limit && matches >= limit)
        {
            return new BrowserSearchStatusText(strings.Format("Records_SearchMatchesFirst", limit, shown), null);
        }

        if (matches == 1)
        {
            return new BrowserSearchStatusText(
                strings.Format(records ? "Records_SearchMatchOne" : "Dialogue_SearchMatchOne", shown), null);
        }

        return new BrowserSearchStatusText(
            strings.Format(records ? "Records_SearchMatches" : "Dialogue_SearchMatches", matches, shown), null);
    }
}

/// <summary>
///     Which Records search is still wanted. Each change of the search box begins a request; the search's slow part
///     (building the index on a worker) awaits, and when it returns the handler asks whether its request is still the
///     latest and the box still holds its query. A search cleared, or typed over, while the index was building is then
///     dropped instead of filtering the tree under a box that no longer asks for it. UI thread only.
/// </summary>
internal sealed class BrowserSearchRequests
{
    private long _latest;

    /// <summary>Begins a request for the box's new text; every earlier request is no longer wanted.</summary>
    /// <returns>The request's ticket.</returns>
    public long Begin()
    {
        return ++_latest;
    }

    /// <summary>
    ///     Whether the request with <paramref name="ticket" /> for <paramref name="query" /> is still wanted.
    /// </summary>
    /// <param name="ticket">The ticket <see cref="Begin" /> returned.</param>
    /// <param name="query">The trimmed query the request searches for.</param>
    /// <param name="boxText">The search box's text now.</param>
    /// <returns>True when no later request began and the box still holds the query.</returns>
    public bool IsWanted(long ticket, string query, string? boxText)
    {
        return ticket == _latest && string.Equals((boxText ?? "").Trim(), query, StringComparison.Ordinal);
    }
}

/// <summary>
///     Whether a record tree row matches the Records search: its name, editor ID, form ID or identity (the editor ID or
///     form ID shown beside the name) contains the query, case ignored. The placement and use words of the detail
///     ("Placed n", "Used n") are never searched: they are counts, not names. A Morrowind response's identity is its
///     topic's name, another record's: it is not searched either, so a topic's name finds the topic row and its
///     responses are reached from it (design P3 section 3.2's drawing).
/// </summary>
internal static class BrowserSearchMatch
{
    /// <summary>Whether a row matches.</summary>
    /// <param name="query">The trimmed query.</param>
    /// <param name="name">The row's display name.</param>
    /// <param name="editorId">The row's editor ID, or null.</param>
    /// <param name="formIdHex">The row's form ID text, or null.</param>
    /// <param name="identity">The identity text shown beside the name, or null.</param>
    /// <param name="identityNamesAnotherRecord">True when the identity is another record's name (a topic's).</param>
    /// <returns>True when the row matches.</returns>
    public static bool Matches(string query, string? name, string? editorId, string? formIdHex, string? identity,
        bool identityNamesAnotherRecord)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Contains(name, query) || Contains(editorId, query) || Contains(formIdHex, query) ||
               (!identityNamesAnotherRecord && Contains(identity, query));
    }

    private static bool Contains(string? text, string query)
    {
        return text?.Contains(query, StringComparison.OrdinalIgnoreCase) == true;
    }
}
