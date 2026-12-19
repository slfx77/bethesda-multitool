using Slfx77.Multitool.Core.Browsing;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Lists the current folder's assets. Include subfolders appends descendant assets.
/// </summary>
/// <remarks>The presentation thread owns this adapter. Its caller retains the exact source snapshot and
/// stops admitting native events before source retirement. Filtering never opens files or acquires leases.
/// Every immediate file or asset is an item. Picture kinds get artwork and the rest get a kind glyph. A container (an archive, a
/// disc image, an installer set) and a plugin are one item each: a leaf's own children are never listed. The name
/// search and the type filter combine as AND, and both hide rows without touching checks or the retained focus.
/// A plugin whose actors are listed (<see cref="AssetActorBranch" />, plan slice A9) is a scope of its own: its
/// actors are the items, searched by name, path and Editor ID as the Actors tab searches, and never checked.
/// The search is <see cref="Search" />, the shared filter's own evaluation over the listing, which may also run off
/// the presentation thread for a large listing (<see cref="CreateRequest" />, <see cref="TryApply" />).
/// Unfiltered views reuse the immutable listing and its matches.</remarks>
internal sealed class AssetGalleryProjection : IDisposable
{
    /// <summary>The rows one part of a parallel search takes; a smaller listing is searched in one part.</summary>
    internal const int SearchPartRows = 32_768;

    private readonly AssetTreeSelection _selection;
    private readonly bool _deferLargeSearch;
    private bool _disposed;
    private AssetNode[] _matches = [];
    private AssetTreeVisibility? _treeVisibility;

    /// <summary>Retains the existing check owner and restores the browser's current query and type filter without changing checks.</summary>
    /// <param name="selection">The exact attached source's check owner.</param>
    /// <param name="query">The retained native search text, independent of the source generation.</param>
    /// <param name="kinds">The retained type filter, independent of the source generation.</param>
    /// <param name="recursive">Whether a folder lists its subfolders' files after its own.</param>
    /// <param name="deferLargeSearch">The UI owns a request worker for a retained query when changing large folders.</param>
    /// <param name="treeVisibility">Visibility of folders under the current file filter.</param>
    /// <param name="includeFolders">Include immediate child folders as navigation items.</param>
    internal AssetGalleryProjection(AssetTreeSelection selection, string query, AssetKindFilter kinds,
        bool recursive = false, bool deferLargeSearch = false, AssetTreeVisibility? treeVisibility = null,
        bool includeFolders = false)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(kinds);
        Recursive = recursive;
        IncludeFolders = includeFolders;
        _deferLargeSearch = deferLargeSearch;
        _treeVisibility = treeVisibility ?? (kinds.IsActive ? AssetTreeVisibility.Compute(selection.Session.Root, kinds) : null);
        _selection = selection;
        Kinds = kinds;
        Query = query;
    }

    /// <summary>
    ///     The assets in listing order, before filtering (<see cref="Listing" />); a plugin's actors in branch
    ///     order.
    /// </summary>
    internal IReadOnlyList<AssetNode> Items { get; private set; } = Array.Empty<AssetNode>();
    /// <summary>
    ///     Whether a folder lists its subfolders' files after its own (Include subfolders). An actor scope ignores it;
    ///     the next folder applies it.
    /// </summary>
    internal bool Recursive { get; private set; }
    private bool IncludeFolders { get; set; }

    /// <summary>Original rows admitted by the committed search and type filter, in listing order.</summary>
    internal IReadOnlyList<AssetNode> VisibleItems { get; private set; } = Array.Empty<AssetNode>();
    /// <summary>
    ///     The search text the visible items are filtered by: the last one committed (<see cref="TrySetQuery" /> or
    ///     <see cref="TryApply" />), which a request that still runs can differ from.
    /// </summary>
    internal string Query { get; private set; }
    /// <summary>The exact folder currently projected, or the plugin whose actors are; null before navigation and after disposal.</summary>
    internal AssetNode? Folder { get; private set; }
    /// <summary>The actors projected when the scope is a plugin's actor list; null for a folder scope.</summary>
    internal AssetActorBranch? Actors { get; private set; }
    /// <summary>The retained gallery focus, including when a filter hides it; separate from the tree's preview.</summary>
    internal AssetNode? Focus { get; private set; }
    /// <summary>The focused row if visible; hidden focus remains available when the query or filter admits it again.</summary>
    internal AssetNode? VisibleFocus => Focus is { } node && PassesCurrentFilters(node) ? node : null;
    /// <summary>The type filter currently applied, retained across folders.</summary>
    internal AssetKindFilter Kinds { get; private set; }
    /// <summary>The count of listed files the type filter excludes; zero when no kind is excluded.</summary>
    internal int OtherCount { get; private set; }
    /// <summary>Whether the borrowed source still admits commands.</summary>
    private bool IsCurrent => !_disposed && !_selection.Checks.Snapshot.CancellationToken.IsCancellationRequested;

    /// <summary>Changes only to an exact current folder; revisiting the same folder preserves tiles and focus.</summary>
    /// <param name="folder">An original folder in the attached immutable tree.</param>
    /// <returns>True only when the gallery scope changed; rejected and same-folder requests leave it untouched.</returns>
    internal bool TryShowFolder(AssetNode folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        if (!IsCurrent || folder.Kind != AssetNodeKind.Folder || ReferenceEquals(Folder, folder) ||
            !_selection.ContainsCurrentNode(_selection.Checks.Snapshot, folder)) return false;
        Replace(folder, null, Listing(folder));
        return true;
    }

    /// <summary>
    ///     Lists the current folder scope again with or without its subfolders, keeping the focus while it is still
    ///     listed. A plugin's actor scope keeps its actors; the choice applies to the next folder.
    /// </summary>
    /// <param name="recursive">Whether a folder lists its subfolders' files after its own.</param>
    /// <returns>True only when the listed items changed.</returns>
    internal bool TrySetRecursive(bool recursive)
    {
        if (!IsCurrent || Recursive == recursive)
        {
            return false;
        }

        Recursive = recursive;
        return RelistFolder();
    }

    /// <summary>Changes immediate navigation rows independently of recursive leaf browsing and tree visibility.</summary>
    internal bool TrySetIncludeFolders(bool include)
    {
        if (!IsCurrent || IncludeFolders == include) return false;
        IncludeFolders = include;
        return RelistFolder();
    }

    private bool RelistFolder()
    {
        if (Actors is not null || Folder is not { } folder)
        {
            return false;
        }

        var focus = Focus;
        Replace(folder, null, Listing(folder));
        if (focus is not null && IsMember(focus))
        {
            Focus = focus;
        }

        return true;
    }

    /// <summary>
    ///     Changes to a plugin's actor list (plan slice A9): the branch's actors in its order. Revisiting the same branch
    ///     preserves tiles and focus.
    /// </summary>
    /// <param name="actors">The actors a current plugin node of the attached tree lists.</param>
    /// <returns>True only when the gallery scope changed.</returns>
    internal bool TryShowActors(AssetActorBranch actors)
    {
        ArgumentNullException.ThrowIfNull(actors);
        if (!IsCurrent || ReferenceEquals(Actors, actors) ||
            !_selection.ContainsCurrentNode(_selection.Checks.Snapshot, actors.Plugin)) return false;
        Replace(actors.Plugin, actors, actors.Actors.ToArray());
        return true;
    }

    /// <summary>
    ///     The scope a node the tree selected opens: a folder shows its files (<see cref="Listing" />); a plugin whose
    ///     actors are listed, or one of those actors, shows the actors; any other leaf shows the folder it is in.
    /// </summary>
    /// <param name="node">The selected node.</param>
    /// <param name="actors">The actors a plugin node of the attached tree lists, or null.</param>
    /// <returns>True only when the gallery scope changed.</returns>
    internal bool TryShowScope(AssetNode node, AssetActorBranch? actors)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (actors is not null && (ReferenceEquals(node, actors.Plugin) || actors.Contains(node)))
        {
            return TryShowActors(actors);
        }

        return TryShowFolder(node.Kind == AssetNodeKind.Folder ? node : node.Parent ?? node);
    }

    /// <summary>
    ///     Filters the listed items' names and original relative paths through the shared literal case-insensitive
    ///     search (<see cref="Search" />), on the calling thread; with <see cref="Recursive" /> that is the folder's
    ///     whole subtree.
    /// </summary>
    /// <param name="query">The exact entered text; no trimming or machine identity changes.</param>
    /// <returns>Whether the source still admitted the query.</returns>
    internal bool TrySetQuery(string query)
    {
        if (!IsCurrent) return false;
        ArgumentNullException.ThrowIfNull(query);
        CommitSearch(query, Search(Items, query, Actors, CancellationToken.None));
        return true;
    }

    /// <summary>
    ///     Captures, on the presentation thread and from references only, the work that brings the gallery to a search
    ///     text and a sort: the listing, the committed search's matches when <paramref name="query" /> is the committed
    ///     one (else the request searches again), the type filter and the actor branch.
    /// </summary>
    /// <param name="query">The search text asked for.</param>
    /// <param name="sort">The sort in effect.</param>
    /// <param name="index">The listing's order index; required with a sort.</param>
    /// <param name="loaded">The made tiles' published values, or null when the sort reads none.</param>
    /// <returns>The request; <see cref="AssetGalleryRequest.Run" /> may run on any thread.</returns>
    internal AssetGalleryRequest CreateRequest(string query, AssetGallerySort sort,
        Func<CancellationToken, AssetGalleryOrderIndex>? index,
        Dictionary<AssetNode, AssetGalleryLoadedValues>? loaded)
    {
        ArgumentNullException.ThrowIfNull(query);
        var matches = string.Equals(query, Query, StringComparison.Ordinal) ? _matches : null;
        return new AssetGalleryRequest(Items, query, matches, Kinds, Actors, sort, index, loaded, _treeVisibility);
    }

    /// <summary>
    ///     Commits a request's search on the presentation thread, unless it is stale: the listing was replaced, the
    ///     type filter changed, or the search it relied on is no longer the committed one. The caller publishes the
    ///     result's order only when this returns true; the visible items then are exactly the order's nodes.
    /// </summary>
    /// <param name="result">A finished request of this projection.</param>
    /// <returns>Whether the result is current and its search (if any) was committed.</returns>
    internal bool TryApply(AssetGalleryRequestResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var request = result.Request;
        if (!IsCurrent || !ReferenceEquals(request.Listing, Items) || !request.Kinds.Equals(Kinds) ||
            !ReferenceEquals(request.TreeVisibility, _treeVisibility))
        {
            return false;
        }

        if (!request.Searches)
        {
            return string.Equals(request.Query, Query, StringComparison.Ordinal);
        }

        CommitSearch(request.Query, result.Matches);
        return true;
    }

    /// <summary>
    ///     The listed items whose name, original relative path or (in an actor scope) Editor ID contains the query,
    ///     ignoring case, in listing order: the shared filter's own evaluation, on a filter of its own per part, so it
    ///     touches no presentation state and may run on any thread. A whitespace query matches every item, as the
    ///     shared filter's does. A listing above <see cref="SearchPartRows" /> rows is searched in parts in parallel
    ///     (<see cref="SearchInParts" />).
    /// </summary>
    /// <param name="items">The listing.</param>
    /// <param name="query">The exact entered text.</param>
    /// <param name="actors">The actor branch whose Editor IDs are also searched, or null.</param>
    /// <param name="token">Stops the search.</param>
    /// <returns>A new array of the matches.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal static AssetNode[] Search(IReadOnlyList<AssetNode> items, string query, AssetActorBranch? actors,
        CancellationToken token) => SearchInParts(items, query, actors, SearchPartRows, token);

    /// <summary>
    ///     <see cref="Search" /> with parts of <paramref name="partRows" /> rows: a longer listing is searched in parts
    ///     in parallel, and the parts are joined in listing order, so the result is the one-part result exactly.
    /// </summary>
    /// <param name="items">The listing.</param>
    /// <param name="query">The exact entered text.</param>
    /// <param name="actors">The actor branch whose Editor IDs are also searched, or null.</param>
    /// <param name="partRows">The rows of one part.</param>
    /// <param name="token">Stops the search.</param>
    /// <returns>A new array of the matches.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal static AssetNode[] SearchInParts(IReadOnlyList<AssetNode> items, string query,
        AssetActorBranch? actors, int partRows, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(partRows);
        if (string.IsNullOrWhiteSpace(query))
        {
            return [.. items];
        }

        var partCount = (items.Count + partRows - 1) / partRows;
        if (partCount <= 1)
        {
            return SearchPart(items, 0, items.Count, query, actors, token);
        }

        var parts = new AssetNode[partCount][];
        try
        {
            Parallel.For(0, partCount, new ParallelOptions { CancellationToken = token }, part =>
            {
                var start = part * partRows;
                parts[part] = SearchPart(items, start, Math.Min(partRows, items.Count - start), query, actors, token);
            });
        }
        catch (AggregateException failure) when (token.IsCancellationRequested)
        {
            // A part that stopped on the token is a cancellation of the whole search, as one part's would be.
            throw new OperationCanceledException("The gallery search was cancelled.", failure, token);
        }

        return [.. parts.SelectMany(static part => part)];
    }

    /// <summary>Applies a type filter to this and every later folder, keeping the query, the checks and the focus.</summary>
    /// <param name="kinds">The kinds to admit; hidden rows stay members and keep their checks.</param>
    /// <returns>Whether the source still admitted the filter.</returns>
    internal bool TrySetKinds(AssetKindFilter kinds, AssetTreeVisibility? treeVisibility = null)
    {
        ArgumentNullException.ThrowIfNull(kinds);
        if (!IsCurrent) return false;
        if (!Kinds.Equals(kinds) || (treeVisibility is not null && !ReferenceEquals(treeVisibility, _treeVisibility)))
        {
            Kinds = kinds;
            _treeVisibility = treeVisibility ?? (kinds.IsActive ? AssetTreeVisibility.Compute(_selection.Session.Root, kinds) : null);
            CountExcludedKinds();
            ApplyKindsToMatches();
        }
        return true;
    }

    /// <summary>Records only a visible original row without opening a preview or changing any export check.</summary>
    /// <param name="node">The row selected by the native gallery.</param>
    /// <returns>Whether the exact row belongs to the currently visible source projection.</returns>
    internal bool TryFocus(AssetNode node)
    {
        if (!IsCurrent || !IsMember(node) || !PassesCurrentFilters(node)) return false;
        Focus = node;
        return true;
    }

    /// <summary>Forwards an exact gallery occurrence to the existing source-wide check owner, even if hidden.</summary>
    /// <param name="node">An original leaf node in this folder; an actor has no check and is refused.</param>
    /// <param name="isChecked">The native boolean check command.</param>
    /// <returns>Whether the source and occurrence admitted the command.</returns>
    internal bool TrySetChecked(AssetNode node, bool isChecked)
    {
        if (!IsCurrent || !IsMember(node) || !_selection.Checks.ContainsNode(node)) return false;
        // Two-way native bindings echo committed checks while the tree is notifying.
        // Read the owner: another node's display mirror may not have been updated yet.
        if (_selection.Checks.GetState(node) == isChecked) return true;
        _selection.SetChecked(_selection.Checks.Snapshot, node, isChecked);
        return true;
    }

    /// <summary>Releases only presentation references; the caller continues to own source lifetime and export checks.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Folder = null;
        Actors = null;
        Focus = null;
        Items = Array.Empty<AssetNode>();
        _matches = [];
        VisibleItems = Items;
        OtherCount = 0;
    }

    /// <summary>
    ///     Replaces the scope's items and its focus. The UI can defer the toolbar query on a large listing
    ///     to its cancellable request worker.
    /// </summary>
    /// <param name="scope">The folder, or the plugin whose actors are listed.</param>
    /// <param name="actors">The branch for an actor scope, else null.</param>
    /// <param name="eligible">The items in display order.</param>
    private void Replace(AssetNode scope, AssetActorBranch? actors, AssetNode[] eligible)
    {
        // Set first: an actor scope's search also reads the branch's Editor IDs.
        Actors = actors;
        Items = Array.AsReadOnly(eligible);
        CountExcludedKinds();
        var query = _deferLargeSearch && eligible.Length > AssetGalleryRequest.SynchronousRows ? string.Empty : Query;
        CommitSearch(query, string.IsNullOrWhiteSpace(query) ? eligible : Search(eligible, query, actors, CancellationToken.None));
        Folder = scope;
        Focus = null;
    }

    /// <summary>Commits the search matches before applying the current kind filter.</summary>
    /// <param name="query">The search text the matches answer.</param>
    /// <param name="matches">The matches over the listed items, in listing order.</param>
    private void CommitSearch(string query, AssetNode[] matches)
    {
        _matches = matches;
        Query = query;
        ApplyKindsToMatches();
    }

    private void CountExcludedKinds() =>
        OtherCount = Kinds.IsActive ? Items.Count(node => node.Kind != AssetNodeKind.Folder && !Kinds.Admits(node.Kind)) : 0;

    private void ApplyKindsToMatches() =>
        VisibleItems = !Kinds.IsActive && string.IsNullOrWhiteSpace(Query)
            ? Items
            : Array.AsReadOnly(!Kinds.IsActive ? _matches : Array.FindAll(_matches, Admits));

    /// <summary>
    ///     A folder's listing: its own assets in builder order, then, when <see cref="Recursive" />, each subfolder's asset
    ///     listing in builder order, depth first, so the list without subfolders is always the first rows of the list
    ///     with them. Only folders are traversed. All children belong to the folder's validated snapshot.
    /// </summary>
    /// <param name="folder">An exact current folder.</param>
    /// <returns>The original nodes in listing order.</returns>
    private AssetNode[] Listing(AssetNode folder)
    {
        var listing = new List<AssetNode>();
        var pending = new Stack<AssetNode>();
        pending.Push(folder);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            var children = current.Children;
            for (var index = 0; index < children.Count; index++)
            {
                var child = children[index];
                if (child.Kind != AssetNodeKind.Folder || (IncludeFolders && ReferenceEquals(current, folder)))
                {
                    listing.Add(child);
                }
            }

            if (!Recursive)
            {
                break;
            }

            // Pushed in reverse so the first subfolder is listed first.
            for (var index = children.Count - 1; index >= 0; index--)
            {
                if (children[index].Kind == AssetNodeKind.Folder)
                {
                    pending.Push(children[index]);
                }
            }
        }

        return listing.ToArray();
    }

    /// <summary>
    ///     Whether a node is listed by the current scope, without a per-item set: the same nodes
    ///     <see cref="Listing" /> lists. An actor scope lists its actors. A folder lists its assets and, with
    ///     <see cref="Recursive" />, files whose ancestors up to the current folder are all folders.
    /// </summary>
    /// <param name="node">Any node.</param>
    /// <returns>Whether the current scope lists it.</returns>
    private bool IsMember(AssetNode node)
    {
        if (Actors is { } actors)
        {
            return actors.Contains(node);
        }

        if (Folder is not { } folder || node.Kind == AssetNodeKind.Actor ||
            !_selection.Checks.ContainsNode(node))
        {
            return false;
        }

        if (node.Kind == AssetNodeKind.Folder)
        {
            return IncludeFolders && ReferenceEquals(node.Parent, folder);
        }

        if (!Recursive)
        {
            return ReferenceEquals(node.Parent, folder);
        }

        for (var ancestor = node.Parent; ancestor is { Kind: AssetNodeKind.Folder }; ancestor = ancestor.Parent)
        {
            if (ReferenceEquals(ancestor, folder))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Searches one part of a listing with a shared filter of its own.</summary>
    /// <param name="items">The listing.</param>
    /// <param name="start">The part's first row.</param>
    /// <param name="count">The part's rows.</param>
    /// <param name="query">A non-whitespace search text.</param>
    /// <param name="actors">The actor branch whose Editor IDs are also searched, or null.</param>
    /// <param name="token">Stops the search between two items.</param>
    /// <returns>The part's matches in listing order.</returns>
    private static AssetNode[] SearchPart(IReadOnlyList<AssetNode> items, int start, int count, string query,
        AssetActorBranch? actors, CancellationToken token)
    {
        var part = new AssetNode[count];
        for (var index = 0; index < count; index++)
        {
            part[index] = items[start + index];
        }

        using var search = new BrowserFilterController<AssetNode>(node => SearchFields(node, actors, token));
        search.SetFilter(query);
        search.ReplaceItems(part);
        return [.. search.VisibleItems];
    }

    /// <summary>The search fields: a node's name and path, and an actor's Editor ID.</summary>
    /// <param name="node">An item.</param>
    /// <param name="actors">The actor branch, or null.</param>
    /// <param name="token">Checked once per item, so a search stops between two items.</param>
    /// <returns>The texts the search matches.</returns>
    private static string?[] SearchFields(AssetNode node, AssetActorBranch? actors, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return [node.Name, node.VirtualPath, actors?.EditorIdOf(node)];
    }

    private bool PassesCurrentFilters(AssetNode node) =>
        Admits(node) && (string.IsNullOrWhiteSpace(Query) || Array.IndexOf(_matches, node) >= 0);

    /// <summary>Whether the current type filter admits this row.</summary>
    private bool Admits(AssetNode node) =>
        Kinds.Admits(node.Kind);
}
