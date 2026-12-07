using System.Diagnostics;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     One request to bring the gallery to what the person asked for, the search text in the box and the Details
///     sort, over the listing a projection holds. <see cref="AssetGalleryProjection.CreateRequest" /> makes it on the
///     UI thread from references only; <see cref="Run" /> does the work on any thread: it reads only the immutable
///     listing, the type filter, the actor branch, the order index and the values captured for the made tiles, and
///     changes nothing. <see cref="AssetGalleryProjection.TryApply" /> commits the result on the UI thread unless the
///     listing, the type filter or the committed search moved on in the meantime.
///     <para>
///         The visible rows are the search's matches the type filter admits, in listing order, exactly as the
///         projection filters them; their order is <see cref="AssetGalleryOrderIndex.Order" />, which equals
///         <see cref="AssetGallerySort.Order{T}" /> over the same rows.
///     </para>
/// </summary>
internal sealed class AssetGalleryRequest
{
    /// <summary>
    ///     The largest listing whose requests the gallery still serves on the UI thread, as before ordering left it. At
    ///     the look's rate (a Type sort of 505,630 rows held the UI thread about 977 ms, a sort costing n log n) a
    ///     sort of 10,000 rows costs about 977 x (10,000 x 13.3) / (505,630 x 18.9), under 14 ms, and a search of
    ///     them about 889 x 10,000 / 505,630, under 18 ms: about one frame, so a small folder keeps the synchronous
    ///     path, with no frame where the old order shows after the click. Every Arena and Battlespire folder is under
    ///     it, and every Daggerfall folder but its root with subfolders (13,842).
    /// </summary>
    internal const int SynchronousRows = 10_000;

    /// <summary>How many rows are walked between two cancellation checks.</summary>
    private const int CancellationStride = 16_384;

    private readonly Func<CancellationToken, AssetGalleryOrderIndex>? _index;
    private readonly Dictionary<AssetNode, AssetGalleryLoadedValues>? _loaded;
    private readonly AssetNode[]? _matches;

    /// <summary>Captures one request (<see cref="AssetGalleryProjection.CreateRequest" /> makes it).</summary>
    /// <param name="listing">The projection's listed nodes.</param>
    /// <param name="query">The search text asked for.</param>
    /// <param name="matches">
    ///     The committed search's matches when <paramref name="query" /> is the committed one, else null.
    /// </param>
    /// <param name="kinds">The type filter in effect.</param>
    /// <param name="actors">The actor branch whose Editor IDs a search also matches, or null.</param>
    /// <param name="sort">The sort in effect.</param>
    /// <param name="index">
    ///     The listing's order index, built or waited for on the thread that runs the request; null without a sort.
    /// </param>
    /// <param name="loaded">The made tiles' published values, or null when the sort reads none.</param>
    internal AssetGalleryRequest(IReadOnlyList<AssetNode> listing, string query, AssetNode[]? matches,
        AssetKindFilter kinds, AssetActorBranch? actors, AssetGallerySort sort,
        Func<CancellationToken, AssetGalleryOrderIndex>? index,
        Dictionary<AssetNode, AssetGalleryLoadedValues>? loaded, AssetTreeVisibility? treeVisibility = null)
    {
        ArgumentNullException.ThrowIfNull(listing);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentNullException.ThrowIfNull(sort);
        if (sort.Column is not null && index is null)
        {
            throw new ArgumentException("A sorted request needs the listing's order index.", nameof(index));
        }

        Listing = listing;
        Query = query;
        _matches = matches;
        Kinds = kinds;
        Actors = actors;
        TreeVisibility = treeVisibility;
        Sort = sort;
        _index = index;
        _loaded = loaded;
    }

    /// <summary>The listing the request was made for.</summary>
    internal IReadOnlyList<AssetNode> Listing { get; }

    /// <summary>The search text asked for.</summary>
    internal string Query { get; }

    /// <summary>Whether the request searches the listing again: its query is not the committed one.</summary>
    internal bool Searches => _matches is null;

    /// <summary>The type filter the visible rows were chosen by.</summary>
    internal AssetKindFilter Kinds { get; }

    internal AssetTreeVisibility? TreeVisibility { get; }

    /// <summary>The actor branch of an actor scope, or null.</summary>
    internal AssetActorBranch? Actors { get; }

    /// <summary>The sort the rows are ordered by.</summary>
    internal AssetGallerySort Sort { get; }

    /// <summary>
    ///     Whether a sort reads what the loader publishes (a decoded size, frame count or duration), so the request
    ///     must carry the made tiles' values.
    /// </summary>
    /// <param name="sort">The sort in effect.</param>
    /// <returns>True for the Dimensions, Frames and Duration columns.</returns>
    internal static bool ReadsLoadedValues(AssetGallerySort sort)
    {
        ArgumentNullException.ThrowIfNull(sort);
        return sort.Column is AssetGalleryColumn.Dimensions or AssetGalleryColumn.Frames
            or AssetGalleryColumn.Duration;
    }

    /// <summary>
    ///     Where the gallery serves the state asked for: here, on the UI thread, for a listing of at most
    ///     <see cref="SynchronousRows" /> rows or when there is nothing to search (the text is the committed one) and
    ///     nothing to order (no sort); nothing at all when the published order already answers the same listing, type
    ///     filter, search text and sort; else a request off the UI thread.
    /// </summary>
    /// <param name="wanted">The listing, type filter, search text in the box and sort in effect now.</param>
    /// <param name="committedQuery">The search text the projection's visible items are filtered by.</param>
    /// <param name="published">The state of the order the gallery published last, or null when none answers.</param>
    /// <returns>The route.</returns>
    internal static AssetGalleryRoute Route(AssetGalleryOrderState wanted, string committedQuery,
        AssetGalleryOrderState? published)
    {
        ArgumentNullException.ThrowIfNull(wanted);
        ArgumentNullException.ThrowIfNull(committedQuery);
        var searches = !string.Equals(wanted.Query, committedQuery, StringComparison.Ordinal);
        if (!searches && wanted.Sort.Column is null && wanted.Equals(published))
        {
            return AssetGalleryRoute.Unchanged;
        }
        if (wanted.Listing.Count <= SynchronousRows || (!searches && wanted.Sort.Column is null))
        {
            return AssetGalleryRoute.Here;
        }

        return wanted.Equals(published) ? AssetGalleryRoute.Unchanged : AssetGalleryRoute.Request;
    }

    /// <summary>Searches when asked, keeps the rows the type filter admits, and orders them.</summary>
    /// <param name="token">Stops the work; the projection is never changed by it.</param>
    /// <returns>
    ///     The matches, the display order, the time the work took, and of it the time spent on the listing's order
    ///     index (waiting for it or building it) and on ordering this request's rows.
    /// </returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal AssetGalleryRequestResult Run(CancellationToken token)
    {
        var timer = Stopwatch.StartNew();
        var matches = _matches ?? AssetGalleryProjection.Search(Listing, Query, Actors, token);
        var rows = VisibleRows(matches, token);
        var order = Order(rows, token, out var indexElapsed, out var orderElapsed);
        return new AssetGalleryRequestResult(this, matches, order, timer.Elapsed, indexElapsed, orderElapsed);
    }

    /// <summary>
    ///     The listing places of the matches the type filter admits, in listing order. The matches are a subsequence of
    ///     the listing (a search keeps the listing's order), so one walk pairs them.
    /// </summary>
    /// <param name="matches">The search's matches.</param>
    /// <param name="token">Stops the walk.</param>
    /// <returns>The visible rows' places in the listing.</returns>
    /// <exception cref="InvalidOperationException">The matches are not a subsequence of the listing.</exception>
    private List<int> VisibleRows(AssetNode[] matches, CancellationToken token)
    {
        var rows = new List<int>(matches.Length);
        var next = 0;
        for (var row = 0; row < Listing.Count && next < matches.Length; row++)
        {
            if (row % CancellationStride == 0)
            {
                token.ThrowIfCancellationRequested();
            }

            var node = Listing[row];
            if (!ReferenceEquals(node, matches[next]))
            {
                continue;
            }

            next++;
            if (node.Kind == AssetNodeKind.Folder ? TreeVisibility?.IsVisible(node) ?? true : Kinds.Admits(node))
            {
                rows.Add(row);
            }
        }

        if (next != matches.Length)
        {
            throw new InvalidOperationException("The search's matches are not in the listing's order.");
        }

        return rows;
    }

    /// <summary>The visible nodes in display order: the listing order without a sort, else the index's order.</summary>
    /// <param name="rows">The visible rows' places in the listing.</param>
    /// <param name="token">Stops the ordering.</param>
    /// <param name="indexElapsed">The time spent on the order index: zero without a sort.</param>
    /// <param name="orderElapsed">The time spent ordering the rows with the index: zero without a sort.</param>
    /// <returns>A new array of nodes in display order.</returns>
    private AssetNode[] Order(List<int> rows, CancellationToken token, out TimeSpan indexElapsed,
        out TimeSpan orderElapsed)
    {
        indexElapsed = TimeSpan.Zero;
        orderElapsed = TimeSpan.Zero;
        var order = new AssetNode[rows.Count];
        if (Sort.Column is null || _index is null)
        {
            for (var position = 0; position < order.Length; position++)
            {
                order[position] = Listing[rows[position]];
            }

            return order;
        }

        var timer = Stopwatch.StartNew();
        var index = _index(token);
        indexElapsed = timer.Elapsed;
        if (index.Count != Listing.Count)
        {
            throw new InvalidOperationException("The order index was built for another listing.");
        }

        timer.Restart();
        var ordered = index.Order(Sort, rows, LoadedRows(rows), token);
        orderElapsed = timer.Elapsed;
        for (var position = 0; position < order.Length; position++)
        {
            order[position] = Listing[ordered[position]];
        }

        return order;
    }

    /// <summary>The made tiles' published values by listing place, for the visible rows with a made tile.</summary>
    /// <param name="rows">The visible rows' places in the listing.</param>
    /// <returns>The values by row, or null when the sort reads none.</returns>
    private Dictionary<int, AssetGalleryLoadedValues>? LoadedRows(List<int> rows)
    {
        if (_loaded is null || !ReadsLoadedValues(Sort))
        {
            return null;
        }

        var loaded = new Dictionary<int, AssetGalleryLoadedValues>(_loaded.Count);
        foreach (var row in rows)
        {
            if (_loaded.TryGetValue(Listing[row], out var values))
            {
                loaded.Add(row, values);
            }
        }

        return loaded;
    }
}
