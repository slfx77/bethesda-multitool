namespace BethesdaMultitool.Core.Ui;

/// <summary>The waits of a reveal: the app's are Task.Delay and Task.Yield; a test holds each one open.</summary>
internal interface IRecordNavigationPause
{
    /// <summary>Waits the given milliseconds (Task.Delay in the app).</summary>
    Task DelayAsync(int milliseconds);

    /// <summary>Lets the dispatcher pump input and layout once (Task.Yield in the app).</summary>
    Task YieldAsync();
}

/// <summary>The app's pauses: exactly the waits the record tree reveal always made.</summary>
internal sealed class RecordNavigationPause : IRecordNavigationPause
{
    /// <summary>The one instance; it holds no state.</summary>
    internal static readonly RecordNavigationPause Default = new();

    private RecordNavigationPause()
    {
    }

    /// <inheritdoc />
    public Task DelayAsync(int milliseconds) => Task.Delay(milliseconds);

    /// <inheritdoc />
    public async Task YieldAsync() => await Task.Yield();
}

/// <summary>The pending (not yet realized) rows of one expanded type group, taken over by a reveal.</summary>
internal interface IRecordRealization
{
    /// <summary>Rows already realized when the reveal took them over.</summary>
    int Loaded { get; }

    /// <summary>All rows of the group.</summary>
    int Count { get; }

    /// <summary>The target's index among all rows, or -1.</summary>
    int TargetIndex { get; }

    /// <summary>Realizes the row at <paramref name="index" /> (adds its tree item).</summary>
    void Realize(int index);

    /// <summary>
    ///     Hands the rows from <paramref name="realizedUntil" /> on back to the scroll loader (none when all are
    ///     realized).
    /// </summary>
    void ReturnRemainder(int realizedUntil);
}

/// <summary>
///     The record tree's synchronous steps; every wait between them belongs to <see cref="RecordTreeReveal" />.
/// </summary>
/// <typeparam name="TRecord">The record browser node type.</typeparam>
/// <typeparam name="TItem">The tree item type (TreeViewNode in the app).</typeparam>
internal interface IRecordTreeSurface<TRecord, TItem> where TRecord : class where TItem : class
{
    /// <summary>Shows the record in the panel (SelectBrowserNode, with history pushes suppressed).</summary>
    void ShowRecord(TRecord record);

    /// <summary>Clears an active search filter and rebuilds the full tree (nothing when no filter is active).</summary>
    void ClearSearchFilter();

    /// <summary>Whether the record tree exists.</summary>
    bool HasTree { get; }

    /// <summary>Finds the record's category and type nodes (the index's captured chain, else a locked scan).</summary>
    bool TryFindParents(TRecord record, out TRecord? category, out TRecord? type);

    /// <summary>The root item showing <paramref name="category" />, or null.</summary>
    TItem? FindRoot(TRecord category);

    /// <summary>The child item of <paramref name="parent" /> showing <paramref name="content" />, or null.</summary>
    TItem? FindChild(TItem parent, TRecord content);

    /// <summary>Expands the item; false when it was already expanded (no wait follows then).</summary>
    bool ExpandNow(TItem item);

    /// <summary>
    ///     Takes over the group's pending rows (removing them from the scroll loader), or null when none.
    /// </summary>
    IRecordRealization? TakePendingRealization(TItem typeItem, TRecord target);

    /// <summary>
    ///     Selects the target through the search filter; false (and nothing done) when it has no FormID text.
    /// </summary>
    bool TryJumpViaFilter(TRecord target);

    /// <summary>Forces a layout pass.</summary>
    void UpdateLayout();

    /// <summary>The realized item of the target under <paramref name="typeItem" /> and its index, or null.</summary>
    TItem? FindRecordItem(TItem typeItem, TRecord target, out int index);

    /// <summary>Selects the item in the tree.</summary>
    void SelectItem(TItem item);

    /// <summary>
    ///     Scrolls near the item's estimated row; false when the tree has no scroll viewer (no wait follows).
    /// </summary>
    bool ScrollNear(TItem categoryItem, TItem typeItem, int recordIndex);

    /// <summary>Brings the item's container into view; false when its container is not realized yet.</summary>
    bool TryBringIntoView(TItem item);
}

/// <summary>
///     Reveals a record in the record tree: panel, filter, parents, expansion, realization, selection, scroll and the
///     bring-into-view retries, with the same waits as before. The ticket is checked before the first publication and
///     after every wait; a superseded reveal stops there, and when only a newer request of the same source took over,
///     it hands its unrealized rows back to the scroll loader.
/// </summary>
internal static class RecordTreeReveal
{
    /// <summary>Rows realized between two yields (the tree's own batch size).</summary>
    internal const int RealizationBatchSize = 200;

    /// <summary>Above this target index the reveal jumps through the search filter instead of realizing rows.</summary>
    internal const int MaxRealizedPrefixNodes = 2_000;

    /// <summary>Rows realized past the target, for scroll context.</summary>
    internal const int TargetLookahead = 50;

    /// <summary>The wait after an expansion, for the TreeView to create the children.</summary>
    internal const int ExpandDelayMs = 50;

    /// <summary>The wait after the scroll, before the layout pass.</summary>
    internal const int ScrollDelayMs = 50;

    /// <summary>The wait between two bring-into-view attempts.</summary>
    internal const int BringIntoViewRetryMs = 100;

    /// <summary>How many times the container is looked for.</summary>
    internal const int BringIntoViewAttempts = 3;

    /// <summary>Reveals <paramref name="target" /> under <paramref name="ticket" />.</summary>
    /// <param name="surface">The tree's steps.</param>
    /// <param name="pause">The waits.</param>
    /// <param name="authority">The document's authority.</param>
    /// <param name="ticket">The request's ticket.</param>
    /// <param name="target">The record to reveal.</param>
    /// <typeparam name="TRecord">The record browser node type.</typeparam>
    /// <typeparam name="TItem">The tree item type.</typeparam>
    /// <returns>How far the reveal got.</returns>
    internal static async Task<RecordNavigationOutcome> RevealAsync<TRecord, TItem>(
        IRecordTreeSurface<TRecord, TItem> surface,
        IRecordNavigationPause pause,
        RecordNavigationAuthority authority,
        RecordNavigationTicket ticket,
        TRecord target)
        where TRecord : class
        where TItem : class
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(pause);
        ArgumentNullException.ThrowIfNull(authority);
        ArgumentNullException.ThrowIfNull(target);

        if (!authority.MayPublish(ticket))
        {
            return RecordNavigationOutcome.Superseded;
        }

        surface.ShowRecord(target);
        surface.ClearSearchFilter();
        if (!surface.HasTree ||
            !surface.TryFindParents(target, out var category, out var type) || category is null || type is null ||
            surface.FindRoot(category) is not { } categoryItem)
        {
            return RecordNavigationOutcome.PanelOnly;
        }

        if (surface.ExpandNow(categoryItem))
        {
            await pause.DelayAsync(ExpandDelayMs);
            if (!authority.MayPublish(ticket))
            {
                return RecordNavigationOutcome.Superseded;
            }
        }

        if (surface.FindChild(categoryItem, type) is not { } typeItem)
        {
            return RecordNavigationOutcome.PanelOnly;
        }

        if (surface.ExpandNow(typeItem))
        {
            await pause.DelayAsync(ExpandDelayMs);
            if (!authority.MayPublish(ticket))
            {
                return RecordNavigationOutcome.Superseded;
            }
        }

        if (surface.TakePendingRealization(typeItem, target) is { } rows)
        {
            if (rows.TargetIndex > MaxRealizedPrefixNodes && surface.TryJumpViaFilter(target))
            {
                return RecordNavigationOutcome.Jumped;
            }

            var loadUntil = rows.TargetIndex >= 0
                ? Math.Min(rows.TargetIndex + TargetLookahead, rows.Count)
                : rows.Count;
            for (var i = rows.Loaded; i < loadUntil; i++)
            {
                rows.Realize(i);
                if ((i - rows.Loaded + 1) % RealizationBatchSize == 0)
                {
                    await pause.YieldAsync();
                    if (!authority.MayPublish(ticket))
                    {
                        // Same source, newer request: the rows stay loadable by scrolling. Another source: the tree
                        // these rows belong to is gone, so nothing is handed back.
                        if (authority.IsSourceCurrent(ticket))
                        {
                            rows.ReturnRemainder(i + 1);
                        }

                        return RecordNavigationOutcome.Superseded;
                    }
                }
            }

            rows.ReturnRemainder(loadUntil);
        }

        surface.UpdateLayout();
        if (surface.FindRecordItem(typeItem, target, out var recordIndex) is not { } recordItem)
        {
            return RecordNavigationOutcome.PanelOnly;
        }

        surface.SelectItem(recordItem);
        if (surface.ScrollNear(categoryItem, typeItem, recordIndex))
        {
            await pause.DelayAsync(ScrollDelayMs);
            if (!authority.MayPublish(ticket))
            {
                return RecordNavigationOutcome.Superseded;
            }

            surface.UpdateLayout();
        }

        for (var attempt = 0; attempt < BringIntoViewAttempts; attempt++)
        {
            if (surface.TryBringIntoView(recordItem))
            {
                return RecordNavigationOutcome.Revealed;
            }

            await pause.DelayAsync(BringIntoViewRetryMs);
            if (!authority.MayPublish(ticket))
            {
                return RecordNavigationOutcome.Superseded;
            }

            surface.UpdateLayout();
        }

        return RecordNavigationOutcome.Revealed;
    }
}
