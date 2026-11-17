namespace BethesdaMultitool.Core.Ui;

/// <summary>What a browser pane's content area shows (QUEST-DIALOGUE-UI P3, design section 5).</summary>
internal enum PaneContent
{
    /// <summary>Nothing is selected yet: the pane says what to pick.</summary>
    Empty,

    /// <summary>The pane's data is being read or built.</summary>
    Loading,

    /// <summary>A search matched nothing.</summary>
    NothingFound,

    /// <summary>The selected item's content.</summary>
    Content,

    /// <summary>The file holds no data of the pane's kind.</summary>
    NoData,

    /// <summary>A restored place is no longer in the loaded file (an InfoBar says so; nothing old is drawn).</summary>
    Stale
}

/// <summary>
///     The one rule every browser pane uses to choose its state, in this order: loading, no data, stale, nothing
///     found (a search with no match), content (something selected), else empty. Ours: the order is the design's.
/// </summary>
internal static class PaneState
{
    /// <summary>The pane's state from what it knows now.</summary>
    /// <param name="loading">The pane's data is being read.</param>
    /// <param name="hasData">The file holds data of the pane's kind (only meaningful when not loading).</param>
    /// <param name="stale">A restored place no longer resolves.</param>
    /// <param name="searchFoundNothing">A search is active and matched nothing.</param>
    /// <param name="hasSelection">Something is selected and resolved.</param>
    /// <returns>The state to draw.</returns>
    internal static PaneContent For(bool loading, bool hasData, bool stale, bool searchFoundNothing,
        bool hasSelection)
    {
        if (loading)
        {
            return PaneContent.Loading;
        }

        if (!hasData)
        {
            return PaneContent.NoData;
        }

        if (stale)
        {
            return PaneContent.Stale;
        }

        if (searchFoundNothing)
        {
            return PaneContent.NothingFound;
        }

        return hasSelection ? PaneContent.Content : PaneContent.Empty;
    }
}
